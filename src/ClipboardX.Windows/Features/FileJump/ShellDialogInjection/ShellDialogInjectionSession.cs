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
    private const uint MemCommit = 0x1000;
    private const uint MemReserve = 0x2000;
    private const uint MemRelease = 0x8000;
    private const uint PageReadWrite = 0x04;
    private const uint ListModulesAll = 0x03;

    private const uint ProcessCreateThread = 0x0002;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint ProcessVmOperation = 0x0008;
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessVmWrite = 0x0020;

    private readonly IntPtr _processHandle;
    private bool _disposed;

    private ShellDialogInjectionSession(IntPtr processHandle, bool targetIs64Bit)
    {
        _processHandle = processHandle;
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
        remoteBase = FindRemoteModule(dllFileName);
        if (remoteBase != IntPtr.Zero)
        {
            ShellNavigateLog.WriteInjector(
                $"DLL already loaded in target: 0x{remoteBase.ToInt64():X}");
            return true;
        }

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
                WaitForSingleObject(thread, 20000);
                GetExitCodeThread(thread, out var exitCode);
                if (exitCode == 0)
                {
                    ShellNavigateLog.WriteInjector(
                        $"remote LoadLibraryW returned NULL for: {dllFullPath}");
                    return false;
                }

                ShellNavigateLog.WriteInjector(
                    $"remote LoadLibraryW exit/HMODULE=0x{exitCode:X}");
            }
            finally
            {
                CloseHandle(thread);
            }
        }
        finally
        {
            VirtualFreeEx(_processHandle, remotePath, 0, MemRelease);
        }

        remoteBase = FindRemoteModule(dllFileName);
        if (remoteBase == IntPtr.Zero)
            ShellNavigateLog.WriteInjector($"FindRemoteModule after load: not found {dllFileName}");
        return remoteBase != IntPtr.Zero;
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
                WaitForSingleObject(thread, timeoutMilliseconds);
                GetExitCodeThread(thread, out exitCode);
                if (!readBack || exitCode != 0)
                    return true;

                returnedPayload = new byte[payload.Length];
                if (!ReadProcessMemory(
                        _processHandle,
                        remotePayload,
                        returnedPayload,
                        (nuint)returnedPayload.Length,
                        out _))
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
            VirtualFreeEx(_processHandle, remotePayload, 0, MemRelease);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CloseHandle(_processHandle);
    }

    private static bool IsTargetProcess64Bit(IntPtr processHandle)
    {
        if (!Environment.Is64BitOperatingSystem)
            return false;
        if (!IsWow64Process(processHandle, out var targetWow))
            return Environment.Is64BitProcess;
        return !targetWow;
    }

    /// <summary>
    /// Reads a remote PE export table. This supports a 64-bit caller inspecting a
    /// 32-bit target module, where local-RVA mapping cannot be used.
    /// </summary>
    private IntPtr FindExportInRemoteModule(IntPtr moduleBase, string exportName)
    {
        if (moduleBase == IntPtr.Zero) return IntPtr.Zero;

        var dosHeader = new byte[64];
        if (!ReadProcessMemory(
                _processHandle,
                moduleBase,
                dosHeader,
                (nuint)dosHeader.Length,
                out _))
            return IntPtr.Zero;
        if (dosHeader[0] != 0x4D || dosHeader[1] != 0x5A)
            return IntPtr.Zero;

        var peOffset = BitConverter.ToInt32(dosHeader, 60);
        var peAddress = (IntPtr)(moduleBase.ToInt64() + peOffset);

        var peHeader = new byte[264];
        if (!ReadProcessMemory(
                _processHandle,
                peAddress,
                peHeader,
                (nuint)peHeader.Length,
                out _))
            return IntPtr.Zero;
        if (peHeader[0] != 0x50 || peHeader[1] != 0x45)
            return IntPtr.Zero;

        var magic = BitConverter.ToUInt16(peHeader, 24);
        var exportDirectoryOffset = magic switch
        {
            0x10B => 24 + 96,
            0x20B => 24 + 112,
            _ => -1,
        };
        if (exportDirectoryOffset < 0) return IntPtr.Zero;

        var exportRva = BitConverter.ToUInt32(peHeader, exportDirectoryOffset);
        if (exportRva == 0) return IntPtr.Zero;

        var exportDirectory = new byte[40];
        if (!ReadProcessMemory(
                _processHandle,
                (IntPtr)(moduleBase.ToInt64() + exportRva),
                exportDirectory,
                (nuint)exportDirectory.Length,
                out _))
            return IntPtr.Zero;

        var numberOfNames = BitConverter.ToInt32(exportDirectory, 24);
        var addressOfFunctions = BitConverter.ToUInt32(exportDirectory, 28);
        var addressOfNames = BitConverter.ToUInt32(exportDirectory, 32);
        var addressOfOrdinals = BitConverter.ToUInt32(exportDirectory, 36);
        if (numberOfNames == 0) return IntPtr.Zero;

        var nameRvas = new byte[numberOfNames * 4];
        if (!ReadProcessMemory(
                _processHandle,
                (IntPtr)(moduleBase.ToInt64() + addressOfNames),
                nameRvas,
                (nuint)nameRvas.Length,
                out _))
            return IntPtr.Zero;

        var ordinals = new byte[numberOfNames * 2];
        if (!ReadProcessMemory(
                _processHandle,
                (IntPtr)(moduleBase.ToInt64() + addressOfOrdinals),
                ordinals,
                (nuint)ordinals.Length,
                out _))
            return IntPtr.Zero;

        var expectedName = Encoding.ASCII.GetBytes(exportName);
        var nameBuffer = new byte[256];
        for (var index = 0; index < numberOfNames; index++)
        {
            var nameRva = BitConverter.ToUInt32(nameRvas, index * 4);
            if (!ReadProcessMemory(
                    _processHandle,
                    (IntPtr)(moduleBase.ToInt64() + nameRva),
                    nameBuffer,
                    (nuint)nameBuffer.Length,
                    out _))
                continue;

            var nullIndex = Array.IndexOf(nameBuffer, (byte)0);
            if (nullIndex < 0) nullIndex = nameBuffer.Length;
            if (nullIndex != expectedName.Length
                || !nameBuffer.AsSpan(0, nullIndex).SequenceEqual(expectedName))
                continue;

            var ordinal = BitConverter.ToUInt16(ordinals, index * 2);
            var functionRvaBytes = new byte[4];
            if (!ReadProcessMemory(
                    _processHandle,
                    (IntPtr)(moduleBase.ToInt64() + addressOfFunctions + ordinal * 4),
                    functionRvaBytes,
                    4,
                    out _))
                return IntPtr.Zero;

            var functionRva = BitConverter.ToUInt32(functionRvaBytes, 0);
            return (IntPtr)(moduleBase.ToInt64() + functionRva);
        }

        return IntPtr.Zero;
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
    private static extern bool ReadProcessMemory(
        IntPtr hProcess,
        IntPtr lpBaseAddress,
        byte[] lpBuffer,
        nuint nSize,
        out UIntPtr lpNumberOfBytesRead);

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
