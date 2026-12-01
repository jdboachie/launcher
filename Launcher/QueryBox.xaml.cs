using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Launcher;

/// <summary>
/// The search field: a single line of text that edits like a TextBox. It isn't one because TextBox's edit engine
/// can't find Segoe UI Variable Display (it only knows the plain family and falls back to Segoe UI), while a
/// TextBlock draws it. So the text is a TextBlock, and the editing TextBox does is done here: typing (WinUI's
/// CharacterReceived, which also carries accented, AltGr and IME input), the caret, selection by keyboard and mouse,
/// word movement, clipboard, undo and the right-click menu.
/// </summary>
public sealed partial class QueryBox : UserControl
{
    private readonly Stack<Snapshot> _undo = new();
    private readonly Stack<Snapshot> _redo = new();
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _blink;
    private string _text = "";
    private int _anchor;
    private int _caret;
    private int[] _stops = [0];   // caret positions: the boundaries between user-perceived characters
    private MeasuredStops _measured = MeasuredStops.None; // the stops as drawn, with their places
    private bool _layoutStale = true;
    private double _offset;       // horizontal scroll, when the text is wider than the box
    private EditKind _lastEdit;
    private char _pendingHighSurrogate;
    private bool _dragging;
    private int _clicks;
    private long _lastClickTime;
    private Point _lastClickPoint;
    private long _caretShownAt;
    private bool _windowActive = true;
    private CommandBarFlyout? _menu;

    public QueryBox()
    {
        InitializeComponent();
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.IBeam);
        _blink = DispatcherQueue.CreateTimer();
        _blink.Tick += (_, _) => Blink();
        GotFocus += (_, _) => UpdateCaret(restartBlink: true);
        LostFocus += (_, _) => UpdateCaret(restartBlink: false);
        CharacterReceived += OnCharacterReceived;
        ContextRequested += OnContextRequested;
        DoubleTapped += (_, e) => e.Handled = true; // clicks are counted in OnPointerPressed
        Loaded += (_, _) => Render();
    }

    /// <summary>Raised whenever the text changes, by typing or by setting <see cref="Text"/>.</summary>
    public event EventHandler? TextChanged;

    /// <summary>Raised when the right-click menu closes, so the owner can put the focus back if it's still open.</summary>
    public event EventHandler? MenuClosed;

    public string Text
    {
        get => _text;
        set
        {
            value ??= "";
            _undo.Clear();
            _redo.Clear();
            _lastEdit = EditKind.None;
            if (value == _text) return;
            SetText(value, value.Length);
        }
    }

    public string PlaceholderText
    {
        get => Placeholder.Text;
        set
        {
            Placeholder.Text = value;
            if (_inToken) InvalidateMeasure();
        }
    }

    /// <summary>Text sizes: the field's own, and a token's, which <see cref="InToken"/> takes.</summary>
    private const double FieldFontSize = 18, TokenFontSize = 16;

    private bool _inToken;

    /// <summary>
    /// Whether the text is typed into a token (a filter's value, as "From …"): then it's a token's size, and the box is
    /// only as wide as what's typed, or its placeholder while empty, so the token holds it snugly and grows with it.
    /// </summary>
    public bool InToken
    {
        get => _inToken;
        set
        {
            if (_inToken == value) return;
            _inToken = value;
            Placeholder.FontSize = Display.FontSize = value ? TokenFontSize : FieldFontSize;
            _layoutStale = true;
            InvalidateMeasure();
            Render();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        if (!_inToken) return size;
        // The text's TextBlock is on a canvas, so it was measured at its full width.
        var width = (_text.Length == 0 ? Placeholder.DesiredSize.Width : Display.DesiredSize.Width) + CaretWidth();
        return new Size(Math.Min(availableSize.Width, Math.Ceiling(width)), size.Height);
    }

    /// <summary>
    /// The window's activation, which XAML focus doesn't follow: the caret only shows (and blinks) in an active window.
    /// </summary>
    public void WindowActivated(bool active)
    {
        _windowActive = active;
        UpdateCaret(restartBlink: active);
    }

    public void CloseMenu() => _menu?.Hide();

    // ---- Editing ---------------------------------------------------------------------------------------------

    private int SelectionStart => Math.Min(_anchor, _caret);
    private int SelectionEnd => Math.Max(_anchor, _caret);
    private bool HasSelection => _anchor != _caret;
    private string SelectedText => _text[SelectionStart..SelectionEnd];

    private void SetText(string text, int caret)
    {
        var old = _text;
        _text = text;
        _anchor = _caret = caret;
        _stops = TextStops.Of(text);
        _layoutStale = true;
        Line.Text = text;
        Placeholder.Opacity = text.Length == 0 ? 1 : 0;
        // In a token, the box is as wide as the text.
        if (_inToken) InvalidateMeasure();
        Render();
        TextChanged?.Invoke(this, EventArgs.Empty);
        if (FrameworkElementAutomationPeer.FromElement(this) is QueryBoxAutomationPeer peer)
        {
            peer.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, old, text);
        }
    }

    /// <summary>Replaces the selection with <paramref name="insert"/>, as typing, pasting and cutting do.</summary>
    private void Replace(string insert, EditKind kind) =>
        ReplaceRange(SelectionStart, SelectionEnd, insert, kind, newStep: HasSelection);

    private void ReplaceRange(int start, int end, string insert, EditKind kind, bool newStep)
    {
        if (start == end && insert.Length == 0) return;
        // Runs of typing (or of deleting) undo together, as in TextBox; anything else is its own step.
        if (newStep || kind == EditKind.Other || kind != _lastEdit) Remember();
        _redo.Clear();
        _lastEdit = kind == EditKind.Typing && insert.Any(char.IsWhiteSpace) ? EditKind.None : kind;
        SetText(_text[..start] + insert + _text[end..], start + insert.Length);
    }

    private void Remember() => _undo.Push(new Snapshot(_text, _anchor, _caret));

    private void Undo()
    {
        if (_undo.Count == 0) return;
        _redo.Push(new Snapshot(_text, _anchor, _caret));
        Restore(_undo.Pop());
    }

    private void Redo()
    {
        if (_redo.Count == 0) return;
        _undo.Push(new Snapshot(_text, _anchor, _caret));
        Restore(_redo.Pop());
    }

    private void Restore(Snapshot snapshot)
    {
        _lastEdit = EditKind.None;
        SetText(snapshot.Text, snapshot.Caret);
        Select(snapshot.Anchor, snapshot.Caret);
    }

    private void Select(int anchor, int caret)
    {
        _anchor = Math.Clamp(anchor, 0, _text.Length);
        _caret = Math.Clamp(caret, 0, _text.Length);
        _lastEdit = EditKind.None;
        Render();
    }

    /// <summary>Moves the caret, extending the selection with Shift.</summary>
    private void MoveTo(int caret, bool extend) => Select(extend ? _anchor : caret, caret);

    private void Copy()
    {
        if (!HasSelection) return;
        var package = new DataPackage();
        package.SetText(SelectedText);
        try
        {
            Clipboard.SetContent(package);
            Clipboard.Flush();
        }
        catch (COMException)
        {
            // The clipboard is busy with another app; like TextBox, just don't copy.
        }
    }

    private void Cut()
    {
        if (!HasSelection) return;
        Copy();
        Replace("", EditKind.Other);
    }

    private async void Paste()
    {
        string text;
        try
        {
            var content = Clipboard.GetContent();
            if (!content.Contains(StandardDataFormats.Text)) return;
            text = await content.GetTextAsync();
        }
        catch (COMException)
        {
            return;
        }
        // One line: line breaks become spaces.
        text = string.Join(' ', text.Split(["\r\n", "\r", "\n"], StringSplitOptions.None)).Replace('\t', ' ');
        Replace(text, EditKind.Other);
    }

    private void SelectAll() => Select(0, _text.Length);

    // ---- Keyboard --------------------------------------------------------------------------------------------

    private void OnCharacterReceived(UIElement sender, CharacterReceivedRoutedEventArgs e)
    {
        var c = e.Character;
        if (char.IsHighSurrogate(c))
        {
            _pendingHighSurrogate = c;
            e.Handled = true;
            return;
        }
        string typed;
        if (char.IsLowSurrogate(c) && _pendingHighSurrogate != 0) typed = new string([_pendingHighSurrogate, c]);
        else if (c < ' ' || c == '\x7F') return; // Enter, Esc, Tab, Backspace and Ctrl+letters arrive as KeyDown
        else typed = c.ToString();
        _pendingHighSurrogate = '\0';
        Replace(typed, EditKind.Typing);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        var ctrl = IsDown(VirtualKey.Control);
        var shift = IsDown(VirtualKey.Shift);
        var alt = IsDown(VirtualKey.Menu);
        var shortcut = ctrl && !alt; // Ctrl+Alt is AltGr, which types characters
        switch (e.Key)
        {
            case VirtualKey.Left:
                if (HasSelection && !shift && !ctrl) MoveTo(SelectionStart, false);
                else MoveTo(ctrl ? PreviousWord(_caret) : PreviousStop(_caret), shift);
                break;
            case VirtualKey.Right:
                if (HasSelection && !shift && !ctrl) MoveTo(SelectionEnd, false);
                else MoveTo(ctrl ? NextWord(_caret) : NextStop(_caret), shift);
                break;
            case VirtualKey.Home:
                MoveTo(0, shift);
                break;
            case VirtualKey.End:
                MoveTo(_text.Length, shift);
                break;
            case VirtualKey.Back:
                if (HasSelection) Replace("", EditKind.Deleting);
                else ReplaceRange(ctrl ? PreviousWord(_caret) : PreviousStop(_caret), _caret, "", EditKind.Deleting, newStep: false);
                break;
            case VirtualKey.Delete when shift && !ctrl:
                Cut();
                break;
            case VirtualKey.Delete:
                if (HasSelection) Replace("", EditKind.Deleting);
                else ReplaceRange(_caret, ctrl ? NextWord(_caret) : NextStop(_caret), "", EditKind.Deleting, newStep: false);
                break;
            case VirtualKey.Insert when shortcut:
                Copy();
                break;
            case VirtualKey.Insert when shift:
                Paste();
                break;
            case VirtualKey.A when shortcut:
                SelectAll();
                break;
            case VirtualKey.C when shortcut:
                Copy();
                break;
            case VirtualKey.X when shortcut:
                Cut();
                break;
            case VirtualKey.V when shortcut:
                Paste();
                break;
            case VirtualKey.Z when shortcut && shift:
            case VirtualKey.Y when shortcut:
                Redo();
                break;
            case VirtualKey.Z when shortcut:
                Undo();
                break;
            default:
                base.OnKeyDown(e);
                return;
        }
        e.Handled = true;
    }

    private static bool IsDown(VirtualKey key) =>
        (InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) != 0;

    // ---- Mouse -----------------------------------------------------------------------------------------------

    protected override void OnPointerPressed(PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed)
        {
            Focus(FocusState.Pointer);
            return;
        }

        // Count clicks the way Windows does: within the double-click time and rectangle of the last one.
        var now = Environment.TickCount64;
        var size = new Size(PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXDOUBLECLK) / PixelScale,
                            PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYDOUBLECLK) / PixelScale);
        var near = Math.Abs(point.Position.X - _lastClickPoint.X) <= size.Width / 2 &&
                   Math.Abs(point.Position.Y - _lastClickPoint.Y) <= size.Height / 2;
        _clicks = near && now - _lastClickTime <= PInvoke.GetDoubleClickTime() ? _clicks % 3 + 1 : 1;
        _lastClickTime = now;
        _lastClickPoint = point.Position;

        Focus(FocusState.Pointer);
        var at = StopAt(point.Position.X);
        switch (_clicks)
        {
            case 1:
                MoveTo(at, IsDown(VirtualKey.Shift));
                _dragging = CapturePointer(e.Pointer);
                break;
            case 2:
                var (start, end) = WordAround(at);
                Select(start, end);
                break;
            default:
                SelectAll();
                break;
        }
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerRoutedEventArgs e)
    {
        if (!_dragging) return;
        MoveTo(StopAt(e.GetCurrentPoint(this).Position.X), extend: true);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerRoutedEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        ReleasePointerCapture(e.Pointer);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerRoutedEventArgs e) => _dragging = false;

    // ---- Right-click menu (TextBox's: Cut, Copy, Paste; Undo, Redo, Select all) --------------------------------

    private void OnContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        Point at;
        if (e.TryGetPosition(this, out var pointer))
        {
            var stop = StopAt(pointer.X);
            if (stop < SelectionStart || stop > SelectionEnd) MoveTo(stop, extend: false);
            at = pointer;
        }
        else
        {
            at = new Point(CaretX() - _offset, ActualHeight);
        }

        var menu = new CommandBarFlyout { ShouldConstrainToRootBounds = false, SystemBackdrop = new AcrylicBackdrop() };
        if (HasSelection) menu.PrimaryCommands.Add(Command("Cut", Symbol.Cut, "Ctrl+X", Cut));
        if (HasSelection) menu.PrimaryCommands.Add(Command("Copy", Symbol.Copy, "Ctrl+C", Copy));
        if (CanPaste()) menu.PrimaryCommands.Add(Command("Paste", Symbol.Paste, "Ctrl+V", Paste));
        if (_undo.Count > 0) menu.SecondaryCommands.Add(Command("Undo", Symbol.Undo, "Ctrl+Z", Undo));
        if (_redo.Count > 0) menu.SecondaryCommands.Add(Command("Redo", Symbol.Redo, "Ctrl+Y", Redo));
        if (_text.Length > 0 && (SelectionStart > 0 || SelectionEnd < _text.Length))
        {
            menu.SecondaryCommands.Add(Command("Select all", Symbol.SelectAll, "Ctrl+A", SelectAll));
        }
        if (menu.PrimaryCommands.Count + menu.SecondaryCommands.Count == 0) return;

        menu.Closed += (_, _) =>
        {
            if (_menu == menu) _menu = null;
            MenuClosed?.Invoke(this, EventArgs.Empty);
        };
        _menu = menu;
        menu.ShowAt(this, new FlyoutShowOptions { Position = at, ShowMode = FlyoutShowMode.Standard });
    }

    private static AppBarButton Command(string label, Symbol symbol, string keys, Action action)
    {
        var button = new AppBarButton { Label = label, Icon = new SymbolIcon(symbol) };
        ToolTipService.SetToolTip(button, $"{label} ({keys})");
        button.Click += (_, _) => action();
        return button;
    }

    private static bool CanPaste()
    {
        try
        {
            return Clipboard.GetContent().Contains(StandardDataFormats.Text);
        }
        catch (COMException)
        {
            return false;
        }
    }

    // ---- Text positions --------------------------------------------------------------------------------------

    // Where the caret stands and moves (see TextStops, tested in Core).
    private int PreviousStop(int i) => TextStops.Previous(_stops, i);
    private int NextStop(int i) => TextStops.Next(_stops, i);
    private int NextWord(int i) => TextStops.NextWord(_text, i);
    private int PreviousWord(int i) => TextStops.PreviousWord(_text, i);
    private (int Start, int End) WordAround(int i) => TextStops.WordAround(_text, i);

    /// <summary>The caret stop nearest to <paramref name="x"/> (relative to the box).</summary>
    private int StopAt(double x)
    {
        EnsureLayout();
        return _measured.Nearest(x + _offset);
    }

    /// <summary>The x of every caret stop, from where the TextBlock actually put each character.</summary>
    private void EnsureLayout()
    {
        if (!_layoutStale || _layingOut) return;
        // Laying out can resize the box (in a token, it's as wide as the text), whose SizeChanged draws it again:
        // that waits (see Render) until the stops are measured, and this drawing goes on with the new size.
        _layingOut = true;
        try
        {
            Display.UpdateLayout();
            var stops = _stops;
            var stopX = new double[stops.Length];
            for (var k = 0; k < stops.Length; k++)
            {
                var i = stops[k];
                if (_text.Length == 0) break;
                var position = i >= _text.Length ? Line.ContentEnd : Line.ContentStart.GetPositionAtOffset(i, LogicalDirection.Forward);
                stopX[k] = position.GetCharacterRect(LogicalDirection.Forward).X;
            }
            // The stops and their places together, so neither is ever read against the other's text.
            _measured = new MeasuredStops(stops, stopX);
            _layoutStale = false;
        }
        finally
        {
            _layingOut = false;
        }
    }

    private bool _layingOut;

    private double CaretX()
    {
        EnsureLayout();
        return _measured.XOf(_caret);
    }

    // ---- Drawing ---------------------------------------------------------------------------------------------

    private double PixelScale => XamlRoot?.RasterizationScale ?? 1;

    private void Surface_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        Surface.Clip = new RectangleGeometry { Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
        Render();
    }

    private void Render()
    {
        // While laying out, the caret stops are half measured; the drawing that laid out finishes the job.
        if (!IsLoaded || _layingOut) return;
        EnsureLayout();

        // Keep the caret in view, and don't leave empty space at the end once the text fits again.
        var width = Surface.ActualWidth;
        var caretWidth = CaretWidth();
        var caretX = CaretX();
        var textWidth = _measured.Width;
        if (caretX - _offset > width - caretWidth) _offset = caretX - width + caretWidth;
        if (caretX - _offset < 0) _offset = caretX;
        _offset = Math.Max(0, Math.Min(_offset, textWidth + caretWidth - width));
        Canvas.SetLeft(Display, -Snap(_offset));

        Display.TextHighlighters.Remove(SelectionHighlight);
        SelectionHighlight.Ranges.Clear();
        if (HasSelection) SelectionHighlight.Ranges.Add(new TextRange { StartIndex = SelectionStart, Length = SelectionEnd - SelectionStart });
        Display.TextHighlighters.Add(SelectionHighlight);

        Caret.Width = caretWidth;
        Caret.Height = Placeholder.ActualHeight;
        Canvas.SetLeft(Caret, Snap(caretX - _offset));
        UpdateCaret(restartBlink: true);
    }

    private double Snap(double dips) => Math.Round(dips * PixelScale) / PixelScale;

    /// <summary>The system caret width (Settings > Accessibility > Text cursor), in pixels.</summary>
    private unsafe double CaretWidth()
    {
        uint pixels = 1;
        PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETCARETWIDTH, 0, &pixels, 0);
        return Math.Max(1, pixels) / PixelScale;
    }

    /// <summary>Shows the caret while focused in an active window with nothing selected, blinking at the system rate.</summary>
    private void UpdateCaret(bool restartBlink)
    {
        var show = FocusState != FocusState.Unfocused && _windowActive && !HasSelection;
        if (!show)
        {
            Caret.Visibility = Visibility.Collapsed;
            _blink.Stop();
            return;
        }
        if (!restartBlink && Caret.Visibility == Visibility.Visible) return;
        Caret.Visibility = Visibility.Visible;
        Caret.Opacity = 1;
        _caretShownAt = Environment.TickCount64;
        var interval = PInvoke.GetCaretBlinkTime();
        if (interval is 0 or uint.MaxValue)
        {
            _blink.Stop(); // blinking is off
            return;
        }
        _blink.Interval = TimeSpan.FromMilliseconds(interval);
        _blink.Start();
    }

    private unsafe void Blink()
    {
        // Like other carets, stop blinking (and stay shown) after a while without typing.
        uint timeout = 5000;
        PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETCARETTIMEOUT, 0, &timeout, 0);
        if (timeout != uint.MaxValue && Environment.TickCount64 - _caretShownAt >= timeout)
        {
            Caret.Opacity = 1;
            _blink.Stop();
            return;
        }
        Caret.Opacity = Caret.Opacity > 0 ? 0 : 1;
    }

    // ---- Accessibility ---------------------------------------------------------------------------------------

    protected override AutomationPeer OnCreateAutomationPeer() => new QueryBoxAutomationPeer(this);

    /// <summary>Screen readers see an edit field with a value, like a TextBox.</summary>
    private sealed partial class QueryBoxAutomationPeer(QueryBox owner) : FrameworkElementAutomationPeer(owner), IValueProvider
    {
        public bool IsReadOnly => false;
        public string Value => owner.Text;
        public void SetValue(string value) => owner.Text = value;
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Edit;
        protected override string GetClassNameCore() => nameof(QueryBox);
        protected override object? GetPatternCore(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Value ? this : base.GetPatternCore(patternInterface);
    }

    private readonly record struct Snapshot(string Text, int Anchor, int Caret);

    private enum EditKind { None, Typing, Deleting, Other }
}
