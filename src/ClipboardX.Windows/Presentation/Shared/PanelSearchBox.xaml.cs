using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;
using UserControl = System.Windows.Controls.UserControl;

namespace ClipboardManager;

public partial class PanelSearchBox : UserControl
{
    private SearchEditorState _searchEditor = new();
    private SearchEditorMouseController? _searchMouseController;
    private bool _alwaysVisible;
    private string _resultCountFormat = "{0} 条结果";
    private int _lastResultCount = -1;

    internal SearchEditorState Editor => _searchEditor;
    public string Text => _searchEditor.Text;
    public bool HasText => _searchEditor.HasText;
    public int CaretIndex => _searchEditor.CaretIndex;
    public int SelectionAnchor => _searchEditor.SelectionAnchor;

    public bool AlwaysVisible
    {
        get => _alwaysVisible;
        set
        {
            _alwaysVisible = value;
            UpdateSearchUI();
        }
    }

    public string ResultCountFormat
    {
        get => _resultCountFormat;
        set
        {
            _resultCountFormat = value;
            if (_lastResultCount >= 0)
                SetResultCount(_lastResultCount);
        }
    }

    public event EventHandler<string>? SearchTextChanged;

    public PanelSearchBox()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateSearchUI();
    }

    internal void AttachEditor(SearchEditorState editor)
    {
        _searchEditor = editor ?? throw new ArgumentNullException(nameof(editor));
        _searchMouseController = null;
        UpdateSearchUI();
    }

    private SearchEditorMouseController SearchMouseController =>
        _searchMouseController ??= new(
            SearchTextBlock,
            _searchEditor,
            () => UpdateSearchUI(notifyChanged: true),
            IsPhysicalShiftDown);

    private static bool IsPhysicalShiftDown() =>
        (Win32.GetAsyncKeyState(Win32.VK_SHIFT) & 0x8000) != 0;

    public void UpdateSearchUI(bool notifyChanged = false)
    {
        var hasSearch = _searchEditor.HasText;
        SearchBarPanel.Visibility = (_alwaysVisible || hasSearch) ? Visibility.Visible : Visibility.Collapsed;

        if (_alwaysVisible || hasSearch)
        {
            var primary = TryFindResource("PrimaryText") as Brush ?? Brushes.White;
            var accent = TryFindResource("AccentBg") as Brush ?? Brushes.Teal;
            SearchMouseController.Render(primary, accent);
        }
        else
        {
            SearchMouseController.ClearVisual();
        }

        if (notifyChanged)
        {
            SearchTextChanged?.Invoke(this, _searchEditor.Text);
        }
    }

    public void SetResultCount(int count)
    {
        _lastResultCount = count;
        if (count >= 0 && (_alwaysVisible || _searchEditor.HasText))
        {
            SearchCountText.Text = string.Format(_resultCountFormat, count);
        }
        else
        {
            SearchCountText.Text = "";
        }
    }

    public void ClearResultCount()
    {
        _lastResultCount = -1;
        SearchCountText.Text = "";
    }

    public void Clear()
    {
        if (!_searchEditor.HasText) return;
        EndSearchMouseSelection();
        if (_searchEditor.Clear())
        {
            UpdateSearchUI(notifyChanged: true);
        }
    }

    public void Reset()
    {
        EndSearchMouseSelection();
        _searchEditor.Reset();
        _lastResultCount = -1;
        UpdateSearchUI(notifyChanged: true);
    }

    public void InsertChar(char character)
    {
        _searchEditor.Insert(character);
        UpdateSearchUI(notifyChanged: true);
    }

    public void InsertPastedText(string? text)
    {
        if (_searchEditor.InsertPastedText(text))
        {
            UpdateSearchUI(notifyChanged: true);
        }
    }

    public void MoveCaretLeft(bool byUnit, bool shift)
    {
        _searchEditor.MoveCaretLeft(byUnit, shift);
        UpdateSearchUI();
    }

    public void MoveCaretRight(bool byUnit, bool shift)
    {
        _searchEditor.MoveCaretRight(byUnit, shift);
        UpdateSearchUI();
    }

    public void MoveCaret(int newIndex, bool extendSelection)
    {
        _searchEditor.MoveCaret(newIndex, extendSelection);
        UpdateSearchUI();
    }

    public void DeleteBackward(bool byUnit)
    {
        if (_searchEditor.DeleteBackward(byUnit))
        {
            UpdateSearchUI(notifyChanged: true);
        }
    }

    public void DeleteForward(bool byUnit)
    {
        if (_searchEditor.DeleteForward(byUnit))
        {
            UpdateSearchUI(notifyChanged: true);
        }
    }

    public void SelectAll()
    {
        _searchEditor.SelectAll();
        UpdateSearchUI();
    }

    public void Undo()
    {
        if (_searchEditor.Undo())
            UpdateSearchUI(notifyChanged: true);
    }

    public void Redo()
    {
        if (_searchEditor.Redo())
            UpdateSearchUI(notifyChanged: true);
    }

    public void Restore(string text, int caretIndex, int selectionAnchor)
    {
        _searchEditor.Restore(text, caretIndex, selectionAnchor);
        UpdateSearchUI(notifyChanged: true);
    }

    public async Task CopySearchSelectionAsync()
    {
        if (!_searchEditor.TryGetSelection(out var start, out var end)) return;
        var selected = _searchEditor.Text[start..end];
        if (string.IsNullOrEmpty(selected)) return;
        try
        {
            System.Windows.Clipboard.SetText(selected);
        }
        catch { }
    }

    public async Task CutSearchSelectionAsync()
    {
        if (!_searchEditor.TryGetSelection(out var start, out var end)) return;
        var selected = _searchEditor.Text[start..end];
        if (string.IsNullOrEmpty(selected)) return;
        try
        {
            System.Windows.Clipboard.SetText(selected);
        }
        catch { }
        if (_searchEditor.DeleteRange(start, end))
            UpdateSearchUI(notifyChanged: true);
    }

    internal bool HandleKeyCommand(SearchEditKeyCommandResolver.Command command)
    {
        switch (command.Kind)
        {
            case SearchEditKeyCommandResolver.CommandKind.MoveBoundary:
                _searchEditor.MoveCaret(command.Value == 0 ? 0 : _searchEditor.Text.Length, command.Shift);
                UpdateSearchUI();
                return true;

            case SearchEditKeyCommandResolver.CommandKind.Paste:
                _ = PasteSystemClipboardAsync();
                return true;

            case SearchEditKeyCommandResolver.CommandKind.SelectAll:
                _searchEditor.SelectAll();
                UpdateSearchUI();
                return true;

            case SearchEditKeyCommandResolver.CommandKind.Copy:
                _ = CopySearchSelectionAsync();
                return true;

            case SearchEditKeyCommandResolver.CommandKind.Cut:
                _ = CutSearchSelectionAsync();
                return true;

            case SearchEditKeyCommandResolver.CommandKind.Redo:
                if (_searchEditor.Redo())
                    UpdateSearchUI(notifyChanged: true);
                return true;

            case SearchEditKeyCommandResolver.CommandKind.Undo:
                if (_searchEditor.Undo())
                    UpdateSearchUI(notifyChanged: true);
                return true;

            case SearchEditKeyCommandResolver.CommandKind.MoveCaret:
                if (command.Value < 0)
                    _searchEditor.MoveCaretLeft(byUnit: true, command.Shift);
                else
                    _searchEditor.MoveCaretRight(byUnit: true, command.Shift);
                UpdateSearchUI();
                return true;

            case SearchEditKeyCommandResolver.CommandKind.Delete:
                var changed = command.Value < 0
                    ? _searchEditor.DeleteBackward(byUnit: true)
                    : _searchEditor.DeleteForward(byUnit: true);
                if (changed)
                    UpdateSearchUI(notifyChanged: true);
                return true;

            default:
                return false;
        }
    }

    public async Task PasteSystemClipboardAsync()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (!System.Windows.Clipboard.ContainsText(System.Windows.TextDataFormat.UnicodeText)) return;
                var text = System.Windows.Clipboard.GetText(System.Windows.TextDataFormat.UnicodeText);
                InsertPastedText(text);
                return;
            }
            catch (ExternalException)
            {
                if (attempt == 4) return;
                await Task.Delay(25);
            }
        }
    }

    public bool TryGetSearchPasteScreenAnchor(out Point anchor, FrameworkElement? fallbackTopLeft = null, FrameworkElement? fallbackHeader = null)
    {
        anchor = default;
        if (PresentationSource.FromVisual(this) == null) return false;

        try
        {
            if (SearchBarPanel.IsVisible && SearchTextBlock.ActualWidth > 0)
            {
                anchor = SearchTextBlock.PointToScreen(
                    new Point(0, Math.Max(SearchTextBlock.ActualHeight, 16)));
                return true;
            }

            if (fallbackTopLeft != null && fallbackHeader != null)
            {
                var mainTopLeft = fallbackTopLeft.PointToScreen(new Point(0, 0));
                var headerBottom = fallbackHeader.PointToScreen(new Point(0, fallbackHeader.ActualHeight));
                anchor = new Point(mainTopLeft.X + 38, headerBottom.Y + 35);
                return true;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    private void SearchTextBlock_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        SearchMouseController.PreviewMouseLeftButtonDown(e);

    private void SearchTextBlock_PreviewMouseMove(object sender, MouseEventArgs e) =>
        SearchMouseController.PreviewMouseMove(e);

    private void SearchTextBlock_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) =>
        SearchMouseController.PreviewMouseLeftButtonUp(e);

    private void SearchTextBlock_LostMouseCapture(object sender, MouseEventArgs e) =>
        _searchMouseController?.LostMouseCapture();

    public void EndSearchMouseSelection() =>
        _searchMouseController?.EndSelection();
}
