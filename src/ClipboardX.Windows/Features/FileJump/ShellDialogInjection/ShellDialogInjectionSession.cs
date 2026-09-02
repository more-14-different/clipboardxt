using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ClipboardManager;

/// <summary>
/// Owns one target-process handle and the remote memory, module and thread operations
/// used by Shell dialog injection.
/// </summary>
internal sealed class ShellDialogInjectionSession : IDisposable
{
    private const string ReleaseExportName = "ClipboardX_RemoteRelease";
    private const uint UnsafeToUnloadExitCode = 0xA0010001;
    private const uint MemCommit = 0x1000;
    private const uint MemReserve = 0x2000;
    private const uint MemRelease = 0x8000;
    private const uint PageReadWrite = 0x04;
    private const uint ListModulesAll = 0x03;
    private const uint WaitObject0 = 0x00000000;

    private const uint ProcessCreateThread = 0x0002;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint ProcessVmOperation = 0x0008;
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessVmWrite = 0x0020;

    private readonly IntPtr _processHandle;
    private readonly RemoteProcessMemoryReader _memoryReader;
    private readonly RemotePeExportReader _peExportReader;
    private readonly RemoteModuleLeaseState _moduleLease = new();
    private bool _disposed;

    private ShellDialogInjectionSession(IntPtr processHandle, bool targetIs64Bit)
    {
        _processHandle = processHandle;
        _memoryReader = new RemoteProcessMemoryReader(processHandle);
        _peExportReader = new RemotePeExportReader(_memoryReader);
        TargetIs64Bit = targetIs64Bit;
    }

    public bool TargetIs64Bit { get; }

    public bool CrossArchitecture => Environment.Is64BitProcess != TargetIs64Bit;

    public static bool TryOpen(uint processId, out ShellDialogInjectionSession session)
    {
        var access = ProcessCreateThread
            | ProcessQueryInformation
            | ProcessVmOperation
            | ProcessVmRead
            | ProcessVmWrite;
        var processHandle = OpenProcess(access, false, processId);
        if (processHandle == IntPtr.Zero)
        {
            ShellNavigateLog.WriteInjectorWin32(
                $"OpenProcess pid={processId} failed",
                Marshal.GetLastWin32Error());
            session = null!;
            return false;
        }

        session = new ShellDialogInjectionSession(
            processHandle,
            IsTargetProcess64Bit(processHandle));
        return true;
    }

    public bool TryEnsureDllLoaded(
        string dllFullPath,
        string dllFileName,
        out IntPtr remoteBase)
    {
        ThrowIfDisposed();
        if (_moduleLease.Module != IntPtr.Zero)
            throw new InvalidOperationException("This injection session already owns a module reference.");

        var existingRemoteBase = FindRemoteModule(dllFileName);
        if (existingRemoteBase != IntPtr.Zero)
        {
            var existingReleaseFunction = FindRemoteReleaseExport(existingRemoteBase);
            if (existingReleaseFunction == IntPtr.Zero)
            {
                // A target may still host the previous DLL version after ClipboardX
                // itself was rebuilt. It has no release export, so acquiring another
                // LoadLibrary reference would leak one reference on every folder poll.
                ShellNavigateLog.WriteInjector(
                    $"legacy DLL already loaded; reusing without acquiring reference: 0x{existingRemoteBase.ToInt64():X}");
                remoteBase = existingRemoteBase;
                return true;
            }

            ShellNavigateLog.WriteInjector(
                $"DLL already loaded in target; acquiring session reference: 0x{existingRemoteBase.ToInt64():X}");
        }
        remoteBase = IntPtr.Zero;

        var pathBytes = Encoding.Unicode.GetBytes(dllFullPath + "\0");
        var remotePath = VirtualAllocEx(
            _processHandle,
            IntPtr.Zero,
            (nuint)pathBytes.Length,
            MemCommit | MemReserve,
            PageReadWrite);
        if (remotePath == IntPtr.Zero)
        {
            ShellNavigateLog.WriteInjectorWin32(
                "VirtualAllocEx(dll path) failed",
                Marshal.GetLastWin32Error());
            return false;
        }

        var retainRemotePath = false;
        try
        {
            if (!WriteProcessMemory(
                    _processHandle,
                    remotePath,
                    pathBytes,
                    (nuint)pathBytes.Length,
                    out _))
            {
                ShellNavigateLog.WriteInjectorWin32(
                    "WriteProcessMemory(dll path) failed",
                    Marshal.GetLastWin32Error());
                return false;
            }

            var loadLibrary = CrossArchitecture
                ? FindExportInRemoteModule(FindRemoteModule("kernel32.dll"), "LoadLibraryW")
                : GetRemoteKernelProcAddress("LoadLibraryW");
            if (loadLibrary == IntPtr.Zero)
            {
                ShellNavigateLog.WriteInjector("Cannot find LoadLibraryW in remote process");
                return false;
            }

            var thread = CreateRemoteThread(
                _processHandle,
                IntPtr.Zero,
                0,
                loadLibrary,
                remotePath,
                0,
                IntPtr.Zero);
            if (thread == IntPtr.Zero)
            {
                ShellNavigateLog.WriteInjectorWin32(
                    "CreateRemoteThread(LoadLibraryW) failed",
                    Marshal.GetLastWin32Error());
                return false;
            }

            try
            {
                var waitResult = WaitForSingleObject(thread, 20000);
                if (waitResult != WaitObject0)
                {
                    ShellNavigateLog.WriteInjector(
                        $"remote LoadLibraryW did not finish wait=0x{waitResult:X}; retaining path memory and module state");
                    _moduleLease.MarkRemoteWorkIncomplete();
                    retainRemotePath = true;
                    return false;
                }

                if (!GetExitCodeThread(thread, out var exitCode) || exitCode == 0)
                {
                    ShellNavigateLog.WriteInjectorWin32(
                        $"remote LoadLibraryW returned no module for: {dllFullPath}",
                        Marshal.GetLastWin32Error());
                    return false;
                }

                ShellNavigateLog.WriteInjector(
                    $"remote LoadLibraryW acquired reference exit/HMODULE=0x{exitCode:X}");
            }
            finally
            {
                CloseHandle(thread);
            }
        }
        finally
        {
            if (!retainRemotePath)
                VirtualFreeEx(_processHandle, remotePath, 0, MemRelease);
        }

        remoteBase = FindRemoteModule(dllFileName);
        if (remoteBase == IntPtr.Zero)
        {
            ShellNavigateLog.WriteInjector($"FindRemoteModule after load: not found {dllFileName}");
            _moduleLease.MarkRemoteWorkIncomplete();
            return false;
        }

        var releaseFunction = FindRemoteReleaseExport(remoteBase);
        _moduleLease.Acquire(remoteBase, releaseFunction);
        if (releaseFunction == IntPtr.Zero)
            ShellNavigateLog.WriteInjector("Cannot resolve remote module release export");
        return true;
    }

    public IntPtr ResolveExport(
        IntPtr remoteModule,
        string localDllPath,
        string exportName)
    {
        ThrowIfDisposed();
        return CrossArchitecture
            ? FindExportInRemoteModule(remoteModule, exportName)
            : GetRemoteExportAddress(remoteModule, localDllPath, exportName);
    }

    public IntPtr FindCrossArchitectureExport(IntPtr remoteModule, string exportName)
    {
        ThrowIfDisposed();
        return FindExportInRemoteModule(remoteModule, exportName);
    }

    public bool TryInvoke(
        IntPtr remoteFunction,
        byte[] payload,
        uint timeoutMilliseconds,
        bool readBack,
        out uint exitCode,
        out byte[]? returnedPayload)
    {
        ThrowIfDisposed();
        exitCode = 0;
        returnedPayload = null;

        var remotePayload = VirtualAllocEx(
            _processHandle,
            IntPtr.Zero,
            (nuint)payload.Length,
            MemCommit | MemReserve,
            PageReadWrite);
        if (remotePayload == IntPtr.Zero)
        {
            ShellNavigateLog.WriteInjectorWin32(
                "VirtualAllocEx payload failed",
                Marshal.GetLastWin32Error());
            return false;
        }

        var retainRemotePayload = false;
        try
        {
            if (!WriteProcessMemory(
                    _processHandle,
                    remotePayload,
                    payload,
                    (nuint)payload.Length,
                    out _))
            {
                ShellNavigateLog.WriteInjectorWin32(
                    "WriteProcessMemory payload failed",
                    Marshal.GetLastWin32Error());
                return false;
            }

            var thread = CreateRemoteThread(
                _processHandle,
                IntPtr.Zero,
                0,
                remoteFunction,
                remotePayload,
                0,
                IntPtr.Zero);
            if (thread == IntPtr.Zero)
            {
                ShellNavigateLog.WriteInjectorWin32(
                    "CreateRemoteThread failed",
                    Marshal.GetLastWin32Error());
                return false;
            }

            try
            {
                var waitResult = WaitForSingleObject(thread, timeoutMilliseconds);
                if (waitResult != WaitObject0)
                {
                    ShellNavigateLog.WriteInjector(
                        $"remote invocation did not finish wait=0x{waitResult:X}; retaining payload and module reference");
                    _moduleLease.MarkRemoteWorkIncomplete();
                    retainRemotePayload = true;
                    return false;
                }

                if (!GetExitCodeThread(thread, out exitCode))
                {
                    ShellNavigateLog.WriteInjectorWin32(
                        "GetExitCodeThread(remote invocation) failed",
                        Marshal.GetLastWin32Error());
                    return false;
                }
                if (exitCode == UnsafeToUnloadExitCode)
                {
                    ShellNavigateLog.WriteInjector(
                        "remote invocation reported an incomplete dialog-thread callback; module release disabled");
                    _moduleLease.MarkRemoteWorkIncomplete();
                }
                if (!readBack || exitCode != 0)
                    return true;

                returnedPayload = new byte[payload.Length];
                if (!_memoryReader.TryRead(remotePayload, returnedPayload))
                {
                    returnedPayload = null;
                    return false;
                }

                return true;
            }
            finally
            {
                CloseHandle(thread);
            }
        }
        finally
        {
            if (!retainRemotePayload)
                VirtualFreeEx(_processHandle, remotePayload, 0, MemRelease);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_moduleLease.ShouldRelease)
            TryReleaseRemoteModule(_moduleLease.Module);
        else if (_moduleLease.Module != IntPtr.Zero)
            ShellNavigateLog.WriteInjector(
                $"remote module release skipped safe={_moduleLease.RemoteWorkCompleted} "
                + $"releaseExport={_moduleLease.ReleaseFunction != IntPtr.Zero} "
                + $"module=0x{_moduleLease.Module.ToInt64():X}");
        CloseHandle(_processHandle);
    }

    private void TryReleaseRemoteModule(IntPtr remoteModule)
    {
        var thread = CreateRemoteThread(
            _processHandle,
            IntPtr.Zero,
            0,
            _moduleLease.ReleaseFunction,
            IntPtr.Zero,
            0,
            IntPtr.Zero);
        if (thread == IntPtr.Zero)
        {
            ShellNavigateLog.WriteInjectorWin32(
                "CreateRemoteThread(module release) failed",
                Marshal.GetLastWin32Error());
            return;
        }

        try
        {
            var waitResult = WaitForSingleObject(thread, 10000);
            if (waitResult != WaitObject0)
            {
                ShellNavigateLog.WriteInjector(
                    $"remote module release did not finish wait=0x{waitResult:X}");
                return;
            }

            ShellNavigateLog.WriteInjector(
                $"remote module reference released module=0x{remoteModule.ToInt64():X}");
            _moduleLease.MarkReleased();
        }
        finally
        {
            CloseHandle(thread);
        }
    }

    private IntPtr FindRemoteReleaseExport(IntPtr remoteModule)
    {
        var releaseFunction = FindExportInRemoteModule(remoteModule, ReleaseExportName);
        return releaseFunction != IntPtr.Zero
            ? releaseFunction
            : FindExportInRemoteModule(remoteModule, $"_{ReleaseExportName}@4");
    }

    private static bool IsTargetProcess64Bit(IntPtr processHandle)
    {
        if (!Environment.Is64BitOperatingSystem)
            return false;
        if (!IsWow64Process(processHandle, out var targetWow))
            return Environment.Is64BitProcess;
        return !targetWow;
    }

    private IntPtr FindExportInRemoteModule(IntPtr moduleBase, string exportName)
    {
        var result = _peExportReader.FindByName(moduleBase, exportName);
        if (result.Status == RemotePeExportLookupStatus.Forwarded)
        {
            ShellNavigateLog.WriteInjector(
                $"remote export {exportName} is forwarded to {result.Forwarder}");
        }

        return result.Status == RemotePeExportLookupStatus.Found
            ? result.Address
            : IntPtr.Zero;
    }

    private static IntPtr GetRemoteExportAddress(
        IntPtr remoteModule,
        string localDllPath,
        string exportName)
    {
        var localModule = LoadLibraryW(localDllPath);
        if (localModule == IntPtr.Zero)
            return IntPtr.Zero;

        try
        {
            var localFunction = GetProcAddress(localModule, exportName);
            if (localFunction == IntPtr.Zero)
                return IntPtr.Zero;
            var rva = localFunction.ToInt64() - localModule.ToInt64();
            return (IntPtr)(remoteModule.ToInt64() + rva);
        }
        finally
        {
            FreeLibrary(localModule);
        }
    }

    private IntPtr GetRemoteKernelProcAddress(string procName)
    {
        var localKernel = GetModuleHandleW("kernel32.dll");
        var remoteKernel = FindRemoteModule("kernel32.dll");
        if (localKernel == IntPtr.Zero || remoteKernel == IntPtr.Zero)
            return IntPtr.Zero;

        var localFunction = GetProcAddress(localKernel, procName);
        if (localFunction == IntPtr.Zero)
            return IntPtr.Zero;
        var rva = localFunction.ToInt64() - localKernel.ToInt64();
        return (IntPtr)(remoteKernel.ToInt64() + rva);
    }

    private IntPtr FindRemoteModule(string fileName)
    {
        var expectedName = fileName.ToLowerInvariant();
        var modules = new IntPtr[4096];
        if (!EnumProcessModulesEx(
                _processHandle,
                modules,
                modules.Length * IntPtr.Size,
                out var written,
                ListModulesAll))
            return IntPtr.Zero;

        var moduleCount = written / IntPtr.Size;
        var pathBuffer = new StringBuilder(2048);
        for (var index = 0; index < moduleCount; index++)
        {
            if (modules[index] == IntPtr.Zero) continue;
            pathBuffer.Clear();
            if (Win32.GetModuleFileNameEx(
                    _processHandle,
                    modules[index],
                    pathBuffer,
                    pathBuffer.Capacity) == 0)
                continue;

            var actualName = Path.GetFileName(pathBuffer.ToString()).ToLowerInvariant();
            if (actualName == expectedName)
                return modules[index];
        }

        return IntPtr.Zero;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(
        uint dwDesiredAccess,
        bool bInheritHandle,
        uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool IsWow64Process(IntPtr hProcess, out bool wow64Process);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAllocEx(
        IntPtr hProcess,
        IntPtr lpAddress,
        nuint dwSize,
        uint flAllocationType,
        uint flProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualFreeEx(
        IntPtr hProcess,
        IntPtr lpAddress,
        nuint dwSize,
        uint dwFreeType);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteProcessMemory(
        IntPtr hProcess,
        IntPtr lpBaseAddress,
        byte[] lpBuffer,
        nuint nSize,
        out UIntPtr lpNumberOfBytesWritten);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateRemoteThread(
        IntPtr hProcess,
        IntPtr lpThreadAttributes,
        nuint dwStackSize,
        IntPtr lpStartAddress,
        IntPtr lpParameter,
        uint dwCreationFlags,
        IntPtr lpThreadId);

    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeThread(IntPtr hThread, out uint lpExitCode);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadLibraryW(string lpLibFileName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FreeLibrary(IntPtr hModule);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string lpModuleName);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
    private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool EnumProcessModulesEx(
        IntPtr hProcess,
        [Out] IntPtr[] lphModule,
        int cb,
        out int lpcbNeeded,
        uint dwFilterFlag);
}
