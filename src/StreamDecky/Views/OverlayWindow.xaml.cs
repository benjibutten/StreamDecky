using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using StreamDecky.Admin;
using StreamDecky.Helpers;
using StreamDecky.Models;
using StreamDecky.Services;
using StreamDecky.ViewModels;

using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace StreamDecky.Views;

public partial class OverlayWindow : Window
{
    public static readonly DependencyProperty OverlayQuickTextSearchQueryProperty = DependencyProperty.Register(
        nameof(OverlayQuickTextSearchQuery),
        typeof(string),
        typeof(OverlayWindow),
        new FrameworkPropertyMetadata(string.Empty, OnOverlayQuickTextSearchQueryChanged));

    public static readonly DependencyProperty HasOverlayQuickTextItemsProperty = DependencyProperty.Register(
        nameof(HasOverlayQuickTextItems),
        typeof(bool),
        typeof(OverlayWindow),
        new PropertyMetadata(false));

    public static readonly DependencyProperty OverlaySelectedQuickTextCollectionIdProperty = DependencyProperty.Register(
        nameof(OverlaySelectedQuickTextCollectionId),
        typeof(string),
        typeof(OverlayWindow),
        new FrameworkPropertyMetadata(string.Empty, OnOverlaySelectedQuickTextCollectionIdChanged));

    public string OverlayQuickTextSearchQuery
    {
        get => (string)GetValue(OverlayQuickTextSearchQueryProperty);
        set => SetValue(OverlayQuickTextSearchQueryProperty, value ?? string.Empty);
    }

    public bool HasOverlayQuickTextItems
    {
        get => (bool)GetValue(HasOverlayQuickTextItemsProperty);
        private set => SetValue(HasOverlayQuickTextItemsProperty, value);
    }

    public string OverlaySelectedQuickTextCollectionId
    {
        get => (string)GetValue(OverlaySelectedQuickTextCollectionIdProperty);
        set => SetValue(OverlaySelectedQuickTextCollectionIdProperty, value ?? string.Empty);
    }

    public IReadOnlyCollection<string> OverlaySelectedQuickTextCategoryIds => _overlaySelectedQuickTextCategoryIds;

    private static void OnOverlayQuickTextSearchQueryChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is OverlayWindow window)
            window.RebuildOverlayQuickTextItems();
    }

    private static void OnOverlaySelectedQuickTextCollectionIdChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is OverlayWindow window)
        {
            window.RebuildOverlayQuickTextCategories();
            window.RebuildOverlayQuickTextItems();
        }
    }

    private enum OverlayNavigationDirection
    {
        None,
        Up,
        Down,
        Left,
        Right
    }

    private const short LeftStickNavigationDeadZone = 16000;
    private static readonly TimeSpan InitialNavigationRepeatDelay = TimeSpan.FromMilliseconds(260);
    private static readonly TimeSpan NavigationRepeatInterval = TimeSpan.FromMilliseconds(130);

    private readonly MainViewModel _viewModel;
    private readonly System.Windows.Threading.DispatcherTimer _gamepadTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(50)
    };
    private bool _isDragging;
    private System.Windows.Point _dragStart;
    private double _startOffsetX;
    private double _startOffsetY;
    private IntPtr _previousForegroundWindow;
    private StickyNoteViewModel? _draggingStickyNote;
    private System.Windows.Point _stickyDragStart;
    private double _stickyStartX;
    private double _stickyStartY;
    private StickyNoteViewModel? _resizingStickyNote;
    private System.Windows.Point _stickyResizeStart;
    private double _stickyResizeStartX;
    private double _stickyResizeStartWidth;
    private double _stickyResizeStartHeight;
    private bool _isDraggingQuickTextPanel;
    private System.Windows.Point _quickTextPanelDragStart;
    private double _quickTextPanelStartX;
    private double _quickTextPanelStartY;
    private bool _isResizingQuickTextPanel;
    private System.Windows.Point _quickTextPanelResizeStart;
    private double _quickTextPanelResizeStartX;
    private double _quickTextPanelResizeStartWidth;
    private double _quickTextPanelResizeStartHeight;
    private bool _isDraggingFormsPanel;
    private System.Windows.Point _formsPanelDragStart;
    private double _formsPanelStartX;
    private double _formsPanelStartY;
    private bool _isResizingFormsPanel;
    private System.Windows.Point _formsPanelResizeStart;
    private double _formsPanelResizeStartX;
    private double _formsPanelResizeStartWidth;
    private double _formsPanelResizeStartHeight;
    private bool _isDraggingMusicWidget;
    private System.Windows.Point _musicWidgetDragStart;
    private double _musicWidgetStartX;
    private double _musicWidgetStartY;
    private bool _isResizingMusicWidget;
    private System.Windows.Point _musicWidgetResizeStart;
    private double _musicWidgetResizeStartX;
    private double _musicWidgetResizeStartWidth;
    private double _musicWidgetResizeStartHeight;
    private bool _isDraggingTextHelper;
    private System.Windows.Point _textHelperDragStart;
    private double _textHelperStartX;
    private double _textHelperStartY;
    private bool _isResizingTextHelper;
    private System.Windows.Point _textHelperResizeStart;
    private double _textHelperResizeStartX;
    private double _textHelperResizeStartWidth;
    private double _textHelperResizeStartHeight;
    private bool _isDraggingMusicSeek;
    private bool _isUpdatingMusicSeekSlider;
    private readonly Dictionary<string, string> _quickTextSessionOverrides = new(StringComparer.Ordinal);
    private readonly HashSet<string> _quickTextEditingIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> _overlaySelectedQuickTextCategoryIds = new(StringComparer.Ordinal);
    private System.Windows.Point _quickTextReorderDragStart;
    private QuickTextCollection? _draggedQuickTextCollection;
    private QuickTextCategory? _draggedQuickTextCategory;
    public ObservableCollection<OverlayQuickTextSessionItemViewModel> OverlayQuickTextItems { get; } = new();
    public ObservableCollection<QuickTextTagAssignmentViewModel> OverlayQuickTextCategories { get; } = new();
    private ushort _previousGamepadButtons;
    private OverlayNavigationDirection _heldNavigationDirection;
    private DateTime _nextNavigationRepeatAtUtc = DateTime.MinValue;

    public OverlayWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        _viewModel.MusicWidget.PropertyChanged += MusicWidget_PropertyChanged;
        InitializeOverlayQuickTextFilters();
        RebuildOverlayQuickTextItems();
        _gamepadTimer.Tick += GamepadTimer_Tick;
    }

    /// <summary>
    /// Shows the overlay. The window instance is reused across open/close cycles,
    /// so all per-session state is reset here rather than in the constructor.
    /// </summary>
    public void ShowOverlay()
    {
        // Save the foreground window (e.g. GTA V) BEFORE our overlay takes focus
        _previousForegroundWindow = OverlayInterop.GetCurrentForegroundWindow();
        ResetQuickTextSessionState();
        Show();
        OverlayInterop.MakeTopmost(this);
        Activate();
        Focus();
        OverlayInterop.ForceFocus(this);
        // The gamepad cursor starts on a button; without a gamepad the editor's selection is left alone.
        if (_viewModel.GamepadSupportEnabled)
            EnsureOverlaySelection();
        Dispatcher.BeginInvoke(new Action(ClampButtonGridToBounds), System.Windows.Threading.DispatcherPriority.Loaded);
        Dispatcher.BeginInvoke(new Action(ClampQuickTextPanelToBounds), System.Windows.Threading.DispatcherPriority.Loaded);
        Dispatcher.BeginInvoke(new Action(ClampFormsPanelToBounds), System.Windows.Threading.DispatcherPriority.Loaded);
        Dispatcher.BeginInvoke(new Action(ClampMusicWidgetToBounds), System.Windows.Threading.DispatcherPriority.Loaded);
        Dispatcher.BeginInvoke(new Action(ClampTextHelperToBounds), System.Windows.Threading.DispatcherPriority.Loaded);

        // The window is reused between sessions, so the widget's own visibility change
        // only fires once; re-focus here for every later open.
        if (_viewModel.TextHelperVisible)
            FocusTextHelperInput(TextHelperInput);

        IgnoreHeldGamepadInput();
        UpdateGamepadPolling();
    }

    /// <summary>
    /// Hides the overlay but keeps the window (and its visual tree) alive so the
    /// next hotkey press shows it instantly instead of rebuilding everything.
    /// </summary>
    public void HideOverlay()
    {
        _gamepadTimer.Stop();
        ResetGamepadNavigationState();
        Hide();
    }

    private void ResetQuickTextSessionState()
    {
        // Temporary quick-text edits are scoped to one overlay session; since the
        // window survives between sessions now, clear them on every show.
        // Rebuild even without session edits: the editor may have changed or
        // removed source items while this reused window was hidden.
        _quickTextSessionOverrides.Clear();
        _quickTextEditingIds.Clear();
        RebuildOverlayQuickTextItems();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CloseOverlay();
            e.Handled = true;
        }
    }

    private void FormHistoryFieldValue_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2
            || sender is not FrameworkElement { DataContext: OverlayFormSubmissionFieldViewModel field }
            || !field.CanEdit)
        {
            return;
        }

        field.BeginEdit();
        e.Handled = true;
    }

    private void FormHistoryFieldEditBox_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not System.Windows.Controls.TextBox textBox || !textBox.IsVisible)
            return;

        Dispatcher.BeginInvoke(() =>
        {
            textBox.Focus();
            textBox.SelectAll();
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    private void FormHistoryFieldEditBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: OverlayFormSubmissionFieldViewModel field })
            field.CommitEdit();
    }

    private void FormHistoryFieldEditBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: OverlayFormSubmissionFieldViewModel field })
            return;

        if (e.Key == Key.Escape)
        {
            field.CancelEdit();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            field.CommitEdit();
            e.Handled = true;
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        CloseOverlay();
    }

    private void QuickTextCollection_DragStart(object sender, MouseButtonEventArgs e)
    {
        _quickTextReorderDragStart = e.GetPosition(this);
        _draggedQuickTextCollection = (sender as FrameworkElement)?.DataContext as QuickTextCollection;
    }

    private void QuickTextCollection_DragMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _draggedQuickTextCollection == null)
            return;

        var position = e.GetPosition(this);
        if (Math.Abs(position.X - _quickTextReorderDragStart.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(position.Y - _quickTextReorderDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        DragDrop.DoDragDrop((DependencyObject)sender, _draggedQuickTextCollection, System.Windows.DragDropEffects.Move);
        _draggedQuickTextCollection = null;
        e.Handled = true;
    }

    private void QuickTextCollection_Drop(object sender, System.Windows.DragEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not QuickTextCollection target)
            return;

        if (e.Data.GetData(typeof(QuickTextCollection)) is QuickTextCollection source)
        {
            _viewModel.MoveQuickTextCollection(source, target);
            e.Handled = true;
        }
    }

    private void QuickTextCategory_DragStart(object sender, MouseButtonEventArgs e)
    {
        _quickTextReorderDragStart = e.GetPosition(this);
        _draggedQuickTextCategory = ((sender as FrameworkElement)?.DataContext as QuickTextTagAssignmentViewModel)?.Category;
    }

    private void QuickTextCategory_DragMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _draggedQuickTextCategory == null)
            return;

        var position = e.GetPosition(this);
        if (Math.Abs(position.X - _quickTextReorderDragStart.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(position.Y - _quickTextReorderDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        DragDrop.DoDragDrop((DependencyObject)sender, _draggedQuickTextCategory, System.Windows.DragDropEffects.Move);
        _draggedQuickTextCategory = null;
        e.Handled = true;
    }

    private void QuickTextCategory_Drop(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetData(typeof(QuickTextCategory)) is QuickTextCategory source
            && (sender as FrameworkElement)?.DataContext is QuickTextTagAssignmentViewModel target)
        {
            _viewModel.MoveQuickTextCategory(source, target.Category);
            e.Handled = true;
        }
    }

    private void ClearOverlayQuickTextSearch_Click(object sender, RoutedEventArgs e)
    {
        OverlayQuickTextSearchQuery = string.Empty;
    }

    private void ClearOverlayQuickTextTags_Click(object sender, RoutedEventArgs e)
    {
        ClearOverlayQuickTextTags();
    }

    public void ClearOverlayQuickTextTags()
    {
        if (_overlaySelectedQuickTextCategoryIds.Count == 0)
            return;

        _overlaySelectedQuickTextCategoryIds.Clear();
        RebuildOverlayQuickTextCategories();
        RebuildOverlayQuickTextItems();
    }

    private void OverlayQuickTextCollection_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is QuickTextCollection collection)
            OverlaySelectedQuickTextCollectionId = collection.Id;
    }

    private void DeckButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is ButtonViewModel buttonVm)
            ExecuteOverlayButton(buttonVm);
    }

    private void DragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDragging = true;
        _dragStart = e.GetPosition(this);
        _startOffsetX = GridTranslate.X;
        _startOffsetY = GridTranslate.Y;
        ((UIElement)sender).CaptureMouse();
        e.Handled = true;
    }

    private void DragHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging) return;

        var pos = e.GetPosition(this);
        var dx = pos.X - _dragStart.X;
        var dy = pos.Y - _dragStart.Y;

        UpdateButtonGridOffset(_startOffsetX + dx, _startOffsetY + dy);
    }

    /// <summary>
    /// Moves the buttons back onto the screen. Their drag handle is above them, so past the
    /// top edge it could not be reached to move them back.
    /// </summary>
    internal void ClampButtonGridToBounds()
    {
        UpdateButtonGridOffset(GridTranslate.X, GridTranslate.Y);
    }

    private void UpdateButtonGridOffset(double desiredX, double desiredY)
    {
        // Where layout centers the grid; the offset is added to this.
        Vector origin = VisualTreeHelper.GetOffset(ButtonGridContainer);

        GridTranslate.X = ClampOffset(desiredX, origin.X, ButtonGridContainer.ActualWidth, OverlayRoot.ActualWidth);
        GridTranslate.Y = ClampOffset(desiredY, origin.Y, ButtonGridContainer.ActualHeight, OverlayRoot.ActualHeight);
    }

    private static double ClampOffset(double desired, double origin, double size, double available) =>
        Math.Max(-origin, Math.Min(desired, available - size - origin));

    private void DragHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        ((UIElement)sender).ReleaseMouseCapture();

        // Save position back to viewmodel
        _viewModel.GridOffsetX = GridTranslate.X;
        _viewModel.GridOffsetY = GridTranslate.Y;
    }

    private void CloseOverlay()
    {
        _viewModel.CloseOverlayCommand.Execute(null);
        HideOverlay();
    }

    /// <summary>
    /// Closes the overlay and gives the keyboard back to the window that had it
    /// before the overlay opened. The editor is moved out of the way only when
    /// that window belongs to another application: minimizing it hides it to
    /// the tray, and restoring it through Win32 afterwards would show a window
    /// WPF still considers hidden, which renders black.
    /// </summary>
    private void HandOffToPreviousWindow()
    {
        var prevHwnd = _previousForegroundWindow;
        _viewModel.InputTarget = InputTarget.ForWindow(prevHwnd, () => _viewModel.IsOverlayOpen);
        CloseOverlay();

        if (!OverlayInterop.BelongsToThisProcess(prevHwnd))
        {
            var mainWindow = System.Windows.Application.Current.MainWindow;
            if (mainWindow != null)
                mainWindow.WindowState = WindowState.Minimized;
        }

        OverlayInterop.ForceSetForegroundWindow(prevHwnd);
    }

    private void OverlayPrevPage_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.PreviousPageCommand.Execute(null);
        EnsureOverlaySelection();
    }

    private void OverlayNextPage_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.NextPageCommand.Execute(null);
        EnsureOverlaySelection();
    }

    private void OverlayPageTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string layoutId })
            return;

        _viewModel.SelectedLayoutId = layoutId;
        EnsureOverlaySelection();
    }

    private void ExecuteOverlayButton(ButtonViewModel buttonVm)
    {
        if (!buttonVm.HasAction)
            return;

        if (buttonVm.ActionType == ActionType.LayoutNavigation)
        {
            _viewModel.FollowNavigationTargetCommand.Execute(buttonVm);
            EnsureOverlaySelection();
            return;
        }

        HandOffToPreviousWindow();
        _viewModel.ExecuteButtonCommand.Execute(buttonVm);
    }

    private void GamepadTimer_Tick(object? sender, EventArgs e)
    {
        if (!_viewModel.GamepadSupportEnabled)
        {
            ResetGamepadNavigationState();
            return;
        }

        if (!XInputInterop.TryGetFirstConnectedState(out var state))
        {
            ResetGamepadNavigationState();
            return;
        }

        EnsureOverlaySelection();

        ushort buttons = state.Gamepad.wButtons;

        // The combination that opens and closes the overlay may contain buttons used in it.
        if (_viewModel.GamepadToggleButtons != 0 && XInputInterop.IsButtonPressed(buttons, _viewModel.GamepadToggleButtons))
        {
            IgnoreHeldGamepadInput();
            return;
        }

        if (IsNewButtonPress(buttons, XInputInterop.GamepadLeftShoulder))
        {
            _viewModel.PreviousPageCommand.Execute(null);
            EnsureOverlaySelection();
        }

        if (IsNewButtonPress(buttons, XInputInterop.GamepadRightShoulder))
        {
            _viewModel.NextPageCommand.Execute(null);
            EnsureOverlaySelection();
        }

        HandleDirectionalNavigation(buttons, state.Gamepad.sThumbLX, state.Gamepad.sThumbLY);

        if (IsNewButtonPress(buttons, XInputInterop.GamepadA) && _viewModel.SelectedButton != null)
            ExecuteOverlayButton(_viewModel.SelectedButton);

        _previousGamepadButtons = buttons;
    }

    private void HandleDirectionalNavigation(ushort buttons, short thumbLX, short thumbLY)
    {
        OverlayNavigationDirection direction = GetDirectionalInput(buttons, thumbLX, thumbLY);
        if (direction == OverlayNavigationDirection.None)
        {
            _heldNavigationDirection = OverlayNavigationDirection.None;
            return;
        }

        DateTime now = DateTime.UtcNow;
        if (_heldNavigationDirection != direction)
        {
            MoveSelection(direction);
            _heldNavigationDirection = direction;
            _nextNavigationRepeatAtUtc = now + InitialNavigationRepeatDelay;
            return;
        }

        if (now >= _nextNavigationRepeatAtUtc)
        {
            MoveSelection(direction);
            _nextNavigationRepeatAtUtc = now + NavigationRepeatInterval;
        }
    }

    private OverlayNavigationDirection GetDirectionalInput(ushort buttons, short thumbLX, short thumbLY)
    {
        if (XInputInterop.IsButtonPressed(buttons, XInputInterop.GamepadDPadUp))
            return OverlayNavigationDirection.Up;
        if (XInputInterop.IsButtonPressed(buttons, XInputInterop.GamepadDPadDown))
            return OverlayNavigationDirection.Down;
        if (XInputInterop.IsButtonPressed(buttons, XInputInterop.GamepadDPadLeft))
            return OverlayNavigationDirection.Left;
        if (XInputInterop.IsButtonPressed(buttons, XInputInterop.GamepadDPadRight))
            return OverlayNavigationDirection.Right;

        // Widen before Math.Abs: a stick pushed fully left/down reports short.MinValue,
        // and Math.Abs(short.MinValue) throws OverflowException.
        int absX = Math.Abs((int)thumbLX);
        int absY = Math.Abs((int)thumbLY);
        if (absX < LeftStickNavigationDeadZone && absY < LeftStickNavigationDeadZone)
            return OverlayNavigationDirection.None;

        if (absX > absY)
            return thumbLX > 0 ? OverlayNavigationDirection.Right : OverlayNavigationDirection.Left;

        return thumbLY > 0 ? OverlayNavigationDirection.Up : OverlayNavigationDirection.Down;
    }

    private void MoveSelection(OverlayNavigationDirection direction)
    {
        var configuredButtons = _viewModel.Buttons.Where(static b => b.IsConfigured).ToList();
        if (configuredButtons.Count == 0)
            return;

        var current = _viewModel.SelectedButton;
        if (current == null || !current.IsConfigured)
        {
            _viewModel.SelectButtonCommand.Execute(configuredButtons[0]);
            return;
        }

        int columns = Math.Max(1, _viewModel.Columns);
        int rows = Math.Max(1, _viewModel.Rows);
        int currentRow = current.Index / columns;
        int currentCol = current.Index % columns;

        ButtonViewModel? bestCandidate = null;
        int bestScore = int.MaxValue;

        foreach (var candidate in configuredButtons)
        {
            if (ReferenceEquals(candidate, current))
                continue;

            int candidateRow = candidate.Index / columns;
            int candidateCol = candidate.Index % columns;

            int rowDelta = candidateRow - currentRow;
            int colDelta = candidateCol - currentCol;

            if (!IsCandidateInDirection(direction, rowDelta, colDelta))
                continue;

            int primaryDistance = direction is OverlayNavigationDirection.Up or OverlayNavigationDirection.Down
                ? Math.Abs(rowDelta)
                : Math.Abs(colDelta);
            int secondaryDistance = direction is OverlayNavigationDirection.Up or OverlayNavigationDirection.Down
                ? Math.Abs(colDelta)
                : Math.Abs(rowDelta);

            int score = (primaryDistance * 100) + secondaryDistance;
            if (score < bestScore)
            {
                bestScore = score;
                bestCandidate = candidate;
            }
        }

        bestCandidate ??= FindWrapCandidate(configuredButtons, current, direction, columns, rows);
        if (bestCandidate != null)
            _viewModel.SelectButtonCommand.Execute(bestCandidate);
    }

    private static bool IsCandidateInDirection(OverlayNavigationDirection direction, int rowDelta, int colDelta)
    {
        return direction switch
        {
            OverlayNavigationDirection.Up => rowDelta < 0,
            OverlayNavigationDirection.Down => rowDelta > 0,
            OverlayNavigationDirection.Left => colDelta < 0,
            OverlayNavigationDirection.Right => colDelta > 0,
            _ => false
        };
    }

    private static ButtonViewModel? FindWrapCandidate(
        IReadOnlyList<ButtonViewModel> candidates,
        ButtonViewModel current,
        OverlayNavigationDirection direction,
        int columns,
        int rows)
    {
        int currentRow = current.Index / columns;
        int currentCol = current.Index % columns;

        ButtonViewModel? bestCandidate = null;
        int bestScore = int.MaxValue;

        foreach (var candidate in candidates)
        {
            if (ReferenceEquals(candidate, current))
                continue;

            int candidateRow = candidate.Index / columns;
            int candidateCol = candidate.Index % columns;

            int score = direction switch
            {
                OverlayNavigationDirection.Right => (candidateCol * 100) + Math.Abs(candidateRow - currentRow),
                OverlayNavigationDirection.Left => ((columns - 1 - candidateCol) * 100) + Math.Abs(candidateRow - currentRow),
                OverlayNavigationDirection.Down => (candidateRow * 100) + Math.Abs(candidateCol - currentCol),
                OverlayNavigationDirection.Up => ((rows - 1 - candidateRow) * 100) + Math.Abs(candidateCol - currentCol),
                _ => int.MaxValue
            };

            if (score < bestScore)
            {
                bestScore = score;
                bestCandidate = candidate;
            }
        }

        return bestCandidate;
    }

    private void EnsureOverlaySelection()
    {
        var configuredButtons = _viewModel.Buttons.Where(static b => b.IsConfigured).ToList();
        if (configuredButtons.Count == 0)
        {
            _viewModel.SelectButtonCommand.Execute(null);
            return;
        }

        var selected = _viewModel.SelectedButton;
        if (selected == null || !selected.IsConfigured || !_viewModel.Buttons.Contains(selected))
            _viewModel.SelectButtonCommand.Execute(configuredButtons[0]);
    }

    private bool IsNewButtonPress(ushort currentButtons, ushort button)
    {
        return XInputInterop.IsButtonPressed(currentButtons, button)
            && !XInputInterop.IsButtonPressed(_previousGamepadButtons, button);
    }

    /// <summary>Makes buttons and directions that are held right now count only once they are pressed again.</summary>
    private void IgnoreHeldGamepadInput()
    {
        if (!XInputInterop.TryGetFirstConnectedState(out var state))
            return;

        _previousGamepadButtons = state.Gamepad.wButtons;
        _heldNavigationDirection = GetDirectionalInput(
            state.Gamepad.wButtons, state.Gamepad.sThumbLX, state.Gamepad.sThumbLY);
        _nextNavigationRepeatAtUtc = DateTime.UtcNow + InitialNavigationRepeatDelay;
    }

    private void ResetGamepadNavigationState()
    {
        _previousGamepadButtons = 0;
        _heldNavigationDirection = OverlayNavigationDirection.None;
        _nextNavigationRepeatAtUtc = DateTime.MinValue;
    }

    private void UpdateGamepadPolling()
    {
        if (_viewModel.GamepadSupportEnabled)
        {
            if (!_gamepadTimer.IsEnabled)
                _gamepadTimer.Start();

            return;
        }

        _gamepadTimer.Stop();
        ResetGamepadNavigationState();
    }

    private void StickyNoteHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is StickyNoteViewModel note)
        {
            if (e.ClickCount >= 2)
            {
                StartInlineTitleEdit(note);
                e.Handled = true;
                return;
            }

            _draggingStickyNote = note;
            _stickyDragStart = e.GetPosition(this);
            _stickyStartX = note.X;
            _stickyStartY = note.Y;
            element.CaptureMouse();
            e.Handled = true;
        }
    }

    private void StickyNoteText_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is StickyNoteViewModel note)
        {
            StartInlineTitleEdit(note);
            e.Handled = true;
        }
    }

    private void StickyNoteTitleEditor_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not System.Windows.Controls.TextBox editor
            || editor.DataContext is not StickyNoteViewModel note)
        {
            return;
        }

        editor.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
        note.IsEditingTitle = false;
    }

    private void StickyNoteTitleEditor_KeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not System.Windows.Controls.TextBox editor
            || editor.DataContext is not StickyNoteViewModel note)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            editor.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
            note.IsEditingTitle = false;
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            // Revert to the currently stored title.
            editor.Text = note.Title;
            note.IsEditingTitle = false;
            e.Handled = true;
        }
    }

    private void StickyNoteHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingStickyNote == null)
            return;

        if (sender is not UIElement element || !element.IsMouseCaptured)
            return;

        var pos = e.GetPosition(this);
        var dx = pos.X - _stickyDragStart.X;
        var dy = pos.Y - _stickyDragStart.Y;

        double maxX = Math.Max(0, ActualWidth - _draggingStickyNote.Width - 12);
        double maxY = Math.Max(0, ActualHeight - _draggingStickyNote.DisplayHeight - 12);

        _draggingStickyNote.X = Math.Clamp(_stickyStartX + dx, 0, maxX);
        _draggingStickyNote.Y = Math.Clamp(_stickyStartY + dy, 0, maxY);
    }

    private void StickyNoteHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is UIElement element && element.IsMouseCaptured)
            element.ReleaseMouseCapture();

        _draggingStickyNote = null;
    }

    private void StickyNoteResizeHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is StickyNoteViewModel note)
        {
            _resizingStickyNote = note;
            _stickyResizeStart = e.GetPosition(this);
            _stickyResizeStartX = note.X;
            _stickyResizeStartWidth = note.Width;
            _stickyResizeStartHeight = note.Height;
            element.CaptureMouse();
            e.Handled = true;
        }
    }

    private void StickyNoteResizeHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (_resizingStickyNote == null)
            return;

        if (sender is not UIElement element || !element.IsMouseCaptured)
            return;

        var pos = e.GetPosition(this);
        var dx = pos.X - _stickyResizeStart.X;
        var dy = pos.Y - _stickyResizeStart.Y;

        double rightEdge = _stickyResizeStartX + _stickyResizeStartWidth;
        double desiredWidth = _stickyResizeStartWidth - dx;
        double maxWidthByRightEdge = Math.Max(StickyNoteViewModel.MinWidth, Math.Min(StickyNoteViewModel.MaxWidth, rightEdge));
        double clampedWidth = Math.Clamp(desiredWidth, StickyNoteViewModel.MinWidth, maxWidthByRightEdge);

        _resizingStickyNote.Width = clampedWidth;
        _resizingStickyNote.Height = _stickyResizeStartHeight + dy;

        double desiredX = rightEdge - _resizingStickyNote.Width;
        double maxX = Math.Max(0, ActualWidth - _resizingStickyNote.Width - 12);
        double maxY = Math.Max(0, ActualHeight - _resizingStickyNote.DisplayHeight - 12);

        _resizingStickyNote.X = Math.Clamp(desiredX, 0, maxX);
        _resizingStickyNote.Y = Math.Clamp(_resizingStickyNote.Y, 0, maxY);

        e.Handled = true;
    }

    private void StickyNoteResizeHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is UIElement element && element.IsMouseCaptured)
            element.ReleaseMouseCapture();

        _resizingStickyNote = null;
    }

    private void StickyNoteResizeRightHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        => StickyNoteResizeHandle_MouseLeftButtonDown(sender, e);

    private void StickyNoteResizeRightHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (_resizingStickyNote == null)
            return;

        if (sender is not UIElement element || !element.IsMouseCaptured)
            return;

        var pos = e.GetPosition(this);
        double dx = pos.X - _stickyResizeStart.X;
        double dy = pos.Y - _stickyResizeStart.Y;

        double maxWidthByBounds = Math.Max(
            StickyNoteViewModel.MinWidth,
            Math.Min(StickyNoteViewModel.MaxWidth, ActualWidth - _stickyResizeStartX - 12));

        _resizingStickyNote.Width = Math.Clamp(
            _stickyResizeStartWidth + dx,
            StickyNoteViewModel.MinWidth,
            maxWidthByBounds);
        _resizingStickyNote.Height = _stickyResizeStartHeight + dy;

        double maxY = Math.Max(0, ActualHeight - _resizingStickyNote.DisplayHeight - 12);
        _resizingStickyNote.Y = Math.Clamp(_resizingStickyNote.Y, 0, maxY);

        e.Handled = true;
    }

    private void StickyNoteResizeRightHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        => StickyNoteResizeHandle_MouseLeftButtonUp(sender, e);

    private void StickyNoteRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is StickyNoteViewModel note)
            _viewModel.RemoveStickyNoteCommand.Execute(note);
    }

    private void StickyNoteColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element
            && element.DataContext is StickyNoteViewModel note
            && element.Tag is string color)
        {
            _viewModel.SetStickyNoteColor(note, color);
        }
    }

    private void StickyNoteMinimize_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is StickyNoteViewModel note)
        {
            note.IsMinimized = !note.IsMinimized;

            double maxX = Math.Max(0, ActualWidth - note.Width - 12);
            double maxY = Math.Max(0, ActualHeight - note.DisplayHeight - 12);
            note.X = Math.Clamp(note.X, 0, maxX);
            note.Y = Math.Clamp(note.Y, 0, maxY);
        }
    }

    private void QuickTextPanelHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingQuickTextPanel = true;
        _quickTextPanelDragStart = e.GetPosition(this);
        _quickTextPanelStartX = _viewModel.QuickTextPanelX;
        _quickTextPanelStartY = _viewModel.QuickTextPanelY;

        if (sender is UIElement element)
            element.CaptureMouse();

        e.Handled = true;
    }

    private void QuickTextPanelHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingQuickTextPanel)
            return;

        if (sender is not UIElement element || !element.IsMouseCaptured)
            return;

        var pos = e.GetPosition(this);
        double dx = pos.X - _quickTextPanelDragStart.X;
        double dy = pos.Y - _quickTextPanelDragStart.Y;

        UpdateQuickTextPanelPosition(_quickTextPanelStartX + dx, _quickTextPanelStartY + dy);
        e.Handled = true;
    }

    private void QuickTextPanelHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is UIElement element && element.IsMouseCaptured)
            element.ReleaseMouseCapture();

        _isDraggingQuickTextPanel = false;
    }

    private void QuickTextCopy_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: OverlayQuickTextSessionItemViewModel item })
            return;

        if (string.IsNullOrWhiteSpace(item.SessionText))
            return;

        try
        {
            System.Windows.Clipboard.SetText(item.SessionText);
        }
        catch
        {
            // Clipboard can fail if another process has it locked.
        }
    }

    private void QuickTextToggleEdit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: OverlayQuickTextSessionItemViewModel item })
            return;

        item.IsEditing = !item.IsEditing;
        if (item.IsEditing)
            FocusQuickTextInlineEditor(item);

        e.Handled = true;
    }

    private void QuickTextInlineEditor_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;

        if (sender is FrameworkElement { DataContext: OverlayQuickTextSessionItemViewModel item })
        {
            item.IsEditing = false;
            e.Handled = true;
        }
    }

    private void UpdateQuickTextPanelPosition(double desiredX, double desiredY)
    {
        double panelWidth = QuickTextPanel.ActualWidth > 1 ? QuickTextPanel.ActualWidth : _viewModel.QuickTextPanelWidth;
        double panelHeight = QuickTextPanel.ActualHeight > 1 ? QuickTextPanel.ActualHeight : _viewModel.QuickTextPanelHeight;

        double maxX = Math.Max(0, ActualWidth - panelWidth - 12);
        double maxY = Math.Max(0, ActualHeight - panelHeight - 12);
        double minY = Math.Min(42, maxY);

        _viewModel.QuickTextPanelX = Math.Clamp(desiredX, 0, maxX);
        _viewModel.QuickTextPanelY = Math.Clamp(desiredY, minY, maxY);
    }

    private void ClampQuickTextPanelToBounds()
    {
        UpdateQuickTextPanelPosition(_viewModel.QuickTextPanelX, _viewModel.QuickTextPanelY);
    }

    private void QuickTextPanelResizeHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isResizingQuickTextPanel = true;
        _quickTextPanelResizeStart = e.GetPosition(this);
        _quickTextPanelResizeStartX = _viewModel.QuickTextPanelX;
        _quickTextPanelResizeStartWidth = _viewModel.QuickTextPanelWidth;
        _quickTextPanelResizeStartHeight = _viewModel.QuickTextPanelHeight;

        if (sender is UIElement element)
            element.CaptureMouse();

        e.Handled = true;
    }

    private void QuickTextPanelResizeHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isResizingQuickTextPanel)
            return;

        if (sender is not UIElement element || !element.IsMouseCaptured)
            return;

        var pos = e.GetPosition(this);
        double dx = pos.X - _quickTextPanelResizeStart.X;
        double dy = pos.Y - _quickTextPanelResizeStart.Y;

        // Match sticky-note resize behavior: bottom-left handle moves the left edge while keeping the right edge anchored.
        double rightEdge = Math.Min(_quickTextPanelResizeStartX + _quickTextPanelResizeStartWidth, ActualWidth - 12);
        double desiredWidth = _quickTextPanelResizeStartWidth - dx;
        double maxWidthByRightEdge = Math.Max(
            Models.DeckProfile.MinQuickTextPanelWidth,
            Math.Min(Models.DeckProfile.MaxQuickTextPanelWidth, rightEdge));
        double clampedWidth = Math.Clamp(desiredWidth, Models.DeckProfile.MinQuickTextPanelWidth, maxWidthByRightEdge);

        double desiredHeight = _quickTextPanelResizeStartHeight + dy;
        double maxHeightByBounds = Math.Min(
            Models.DeckProfile.MaxQuickTextPanelHeight,
            Math.Max(Models.DeckProfile.MinQuickTextPanelHeight, ActualHeight - _viewModel.QuickTextPanelY - 12));
        double clampedHeight = Math.Clamp(desiredHeight, Models.DeckProfile.MinQuickTextPanelHeight, maxHeightByBounds);

        double desiredX = rightEdge - clampedWidth;
        double maxX = Math.Max(0, ActualWidth - clampedWidth - 12);
        _viewModel.QuickTextPanelX = Math.Clamp(desiredX, 0, maxX);
        _viewModel.QuickTextPanelWidth = clampedWidth;
        _viewModel.QuickTextPanelHeight = clampedHeight;
        ClampQuickTextPanelToBounds();

        e.Handled = true;
    }

    private void QuickTextPanelResizeHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is UIElement element && element.IsMouseCaptured)
            element.ReleaseMouseCapture();

        _isResizingQuickTextPanel = false;
    }

    private void QuickTextPanelResizeRightHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        => QuickTextPanelResizeHandle_MouseLeftButtonDown(sender, e);

    private void QuickTextPanelResizeRightHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isResizingQuickTextPanel)
            return;

        if (sender is not UIElement element || !element.IsMouseCaptured)
            return;

        var pos = e.GetPosition(this);
        double dx = pos.X - _quickTextPanelResizeStart.X;
        double dy = pos.Y - _quickTextPanelResizeStart.Y;

        double maxWidthByBounds = Math.Min(
            Models.DeckProfile.MaxQuickTextPanelWidth,
            Math.Max(Models.DeckProfile.MinQuickTextPanelWidth, ActualWidth - _quickTextPanelResizeStartX - 12));
        double clampedWidth = Math.Clamp(
            _quickTextPanelResizeStartWidth + dx,
            Models.DeckProfile.MinQuickTextPanelWidth,
            maxWidthByBounds);

        double maxHeightByBounds = Math.Min(
            Models.DeckProfile.MaxQuickTextPanelHeight,
            Math.Max(Models.DeckProfile.MinQuickTextPanelHeight, ActualHeight - _viewModel.QuickTextPanelY - 12));
        double clampedHeight = Math.Clamp(
            _quickTextPanelResizeStartHeight + dy,
            Models.DeckProfile.MinQuickTextPanelHeight,
            maxHeightByBounds);

        _viewModel.QuickTextPanelWidth = clampedWidth;
        _viewModel.QuickTextPanelHeight = clampedHeight;
        ClampQuickTextPanelToBounds();

        e.Handled = true;
    }

    private void QuickTextPanelResizeRightHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        => QuickTextPanelResizeHandle_MouseLeftButtonUp(sender, e);

    private void FormsPanelHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingFormsPanel = true;
        _formsPanelDragStart = e.GetPosition(this);
        _formsPanelStartX = _viewModel.FormsPanelX;
        _formsPanelStartY = _viewModel.FormsPanelY;

        if (sender is UIElement element)
            element.CaptureMouse();

        e.Handled = true;
    }

    private void FormsPanelHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingFormsPanel)
            return;

        if (sender is not UIElement element || !element.IsMouseCaptured)
            return;

        var pos = e.GetPosition(this);
        double dx = pos.X - _formsPanelDragStart.X;
        double dy = pos.Y - _formsPanelDragStart.Y;

        UpdateFormsPanelPosition(_formsPanelStartX + dx, _formsPanelStartY + dy);
        e.Handled = true;
    }

    private void FormsPanelHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is UIElement element && element.IsMouseCaptured)
            element.ReleaseMouseCapture();

        _isDraggingFormsPanel = false;
    }

    private void UpdateFormsPanelPosition(double desiredX, double desiredY)
    {
        double panelWidth = FormsPanel.ActualWidth > 1 ? FormsPanel.ActualWidth : _viewModel.FormsPanelWidth;
        double panelHeight = FormsPanel.ActualHeight > 1 ? FormsPanel.ActualHeight : _viewModel.FormsPanelHeight;

        double maxX = Math.Max(0, ActualWidth - panelWidth - 12);
        double maxY = Math.Max(0, ActualHeight - panelHeight - 12);
        double minY = Math.Min(42, maxY);

        _viewModel.FormsPanelX = Math.Clamp(desiredX, 0, maxX);
        _viewModel.FormsPanelY = Math.Clamp(desiredY, minY, maxY);
    }

    private void ClampFormsPanelToBounds()
    {
        UpdateFormsPanelPosition(_viewModel.FormsPanelX, _viewModel.FormsPanelY);
    }

    private void FormsPanelResizeHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isResizingFormsPanel = true;
        _formsPanelResizeStart = e.GetPosition(this);
        _formsPanelResizeStartX = _viewModel.FormsPanelX;
        _formsPanelResizeStartWidth = _viewModel.FormsPanelWidth;
        _formsPanelResizeStartHeight = _viewModel.FormsPanelHeight;

        if (sender is UIElement element)
            element.CaptureMouse();

        e.Handled = true;
    }

    private void FormsPanelResizeHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isResizingFormsPanel)
            return;

        if (sender is not UIElement element || !element.IsMouseCaptured)
            return;

        var pos = e.GetPosition(this);
        double dx = pos.X - _formsPanelResizeStart.X;
        double dy = pos.Y - _formsPanelResizeStart.Y;

        // Match quick-text resize behavior: bottom-left handle moves the left edge while keeping the right edge anchored.
        double rightEdge = Math.Min(_formsPanelResizeStartX + _formsPanelResizeStartWidth, ActualWidth - 12);
        double desiredWidth = _formsPanelResizeStartWidth - dx;
        double maxWidthByRightEdge = Math.Max(
            Models.DeckProfile.MinFormsPanelWidth,
            Math.Min(Models.DeckProfile.MaxFormsPanelWidth, rightEdge));
        double clampedWidth = Math.Clamp(desiredWidth, Models.DeckProfile.MinFormsPanelWidth, maxWidthByRightEdge);

        double desiredHeight = _formsPanelResizeStartHeight + dy;
        double maxHeightByBounds = Math.Min(
            Models.DeckProfile.MaxFormsPanelHeight,
            Math.Max(Models.DeckProfile.MinFormsPanelHeight, ActualHeight - _viewModel.FormsPanelY - 12));
        double clampedHeight = Math.Clamp(desiredHeight, Models.DeckProfile.MinFormsPanelHeight, maxHeightByBounds);

        double desiredX = rightEdge - clampedWidth;
        double maxX = Math.Max(0, ActualWidth - clampedWidth - 12);
        _viewModel.FormsPanelX = Math.Clamp(desiredX, 0, maxX);
        _viewModel.FormsPanelWidth = clampedWidth;
        _viewModel.FormsPanelHeight = clampedHeight;
        ClampFormsPanelToBounds();

        e.Handled = true;
    }

    private void FormsPanelResizeHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is UIElement element && element.IsMouseCaptured)
            element.ReleaseMouseCapture();

        _isResizingFormsPanel = false;
    }

    private void FormsPanelResizeRightHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        => FormsPanelResizeHandle_MouseLeftButtonDown(sender, e);

    private void FormsPanelResizeRightHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isResizingFormsPanel)
            return;

        if (sender is not UIElement element || !element.IsMouseCaptured)
            return;

        var pos = e.GetPosition(this);
        double dx = pos.X - _formsPanelResizeStart.X;
        double dy = pos.Y - _formsPanelResizeStart.Y;

        double maxWidthByBounds = Math.Min(
            Models.DeckProfile.MaxFormsPanelWidth,
            Math.Max(Models.DeckProfile.MinFormsPanelWidth, ActualWidth - _formsPanelResizeStartX - 12));
        double clampedWidth = Math.Clamp(
            _formsPanelResizeStartWidth + dx,
            Models.DeckProfile.MinFormsPanelWidth,
            maxWidthByBounds);

        double maxHeightByBounds = Math.Min(
            Models.DeckProfile.MaxFormsPanelHeight,
            Math.Max(Models.DeckProfile.MinFormsPanelHeight, ActualHeight - _viewModel.FormsPanelY - 12));
        double clampedHeight = Math.Clamp(
            _formsPanelResizeStartHeight + dy,
            Models.DeckProfile.MinFormsPanelHeight,
            maxHeightByBounds);

        _viewModel.FormsPanelWidth = clampedWidth;
        _viewModel.FormsPanelHeight = clampedHeight;
        ClampFormsPanelToBounds();

        e.Handled = true;
    }

    private void FormsPanelResizeRightHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        => FormsPanelResizeHandle_MouseLeftButtonUp(sender, e);

    private async void FormSend_Click(object sender, RoutedEventArgs e)
    {
        string renderedText = _viewModel.GetRenderedFormText();
        if (string.IsNullOrWhiteSpace(renderedText))
            return;

        if (!await _viewModel.RecordFormSubmissionAsync(renderedText))
            return;

        HandOffToPreviousWindow();
        _viewModel.ExecuteFormSendAction(renderedText);
    }

    private void MusicWidgetHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingMusicWidget = true;
        _musicWidgetDragStart = e.GetPosition(this);
        _musicWidgetStartX = _viewModel.MusicWidgetX;
        _musicWidgetStartY = _viewModel.MusicWidgetY;

        if (sender is UIElement element)
            element.CaptureMouse();

        e.Handled = true;
    }

    private void MusicWidgetHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingMusicWidget)
            return;

        if (sender is not UIElement element || !element.IsMouseCaptured)
            return;

        var pos = e.GetPosition(this);
        double dx = pos.X - _musicWidgetDragStart.X;
        double dy = pos.Y - _musicWidgetDragStart.Y;

        UpdateMusicWidgetPosition(_musicWidgetStartX + dx, _musicWidgetStartY + dy);
        e.Handled = true;
    }

    private void MusicWidgetHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is UIElement element && element.IsMouseCaptured)
            element.ReleaseMouseCapture();

        _isDraggingMusicWidget = false;
    }

    private void UpdateMusicWidgetPosition(double desiredX, double desiredY)
    {
        double panelWidth = MusicWidgetPanel.ActualWidth > 1 ? MusicWidgetPanel.ActualWidth : _viewModel.MusicWidgetWidth;
        double panelHeight = MusicWidgetPanel.ActualHeight > 1 ? MusicWidgetPanel.ActualHeight : _viewModel.MusicWidgetHeight;

        double maxX = Math.Max(0, ActualWidth - panelWidth - 12);
        double maxY = Math.Max(0, ActualHeight - panelHeight - 12);
        double minY = Math.Min(42, maxY);

        _viewModel.MusicWidgetX = Math.Clamp(desiredX, 0, maxX);
        _viewModel.MusicWidgetY = Math.Clamp(desiredY, minY, maxY);
    }

    private void ClampMusicWidgetToBounds()
    {
        UpdateMusicWidgetPosition(_viewModel.MusicWidgetX, _viewModel.MusicWidgetY);
    }

    private void MusicWidgetResizeHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isResizingMusicWidget = true;
        _musicWidgetResizeStart = e.GetPosition(this);
        _musicWidgetResizeStartX = _viewModel.MusicWidgetX;
        _musicWidgetResizeStartWidth = _viewModel.MusicWidgetWidth;
        _musicWidgetResizeStartHeight = _viewModel.MusicWidgetHeight;

        if (sender is UIElement element)
            element.CaptureMouse();

        e.Handled = true;
    }

    private void MusicWidgetResizeHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isResizingMusicWidget)
            return;

        if (sender is not UIElement element || !element.IsMouseCaptured)
            return;

        var pos = e.GetPosition(this);
        double dx = pos.X - _musicWidgetResizeStart.X;
        double dy = pos.Y - _musicWidgetResizeStart.Y;

        // Bottom-left handle: the left edge follows the mouse while the right edge stays anchored.
        double rightEdge = Math.Min(_musicWidgetResizeStartX + _musicWidgetResizeStartWidth, ActualWidth - 12);
        double desiredWidth = _musicWidgetResizeStartWidth - dx;
        double maxWidthByRightEdge = Math.Max(
            Models.DeckProfile.MinMusicWidgetWidth,
            Math.Min(Models.DeckProfile.MaxMusicWidgetWidth, rightEdge));
        double clampedWidth = Math.Clamp(desiredWidth, Models.DeckProfile.MinMusicWidgetWidth, maxWidthByRightEdge);

        double desiredHeight = _musicWidgetResizeStartHeight + dy;
        double maxHeightByBounds = Math.Min(
            Models.DeckProfile.MaxMusicWidgetHeight,
            Math.Max(Models.DeckProfile.MinMusicWidgetHeight, ActualHeight - _viewModel.MusicWidgetY - 12));
        double clampedHeight = Math.Clamp(desiredHeight, Models.DeckProfile.MinMusicWidgetHeight, maxHeightByBounds);

        double desiredX = rightEdge - clampedWidth;
        double maxX = Math.Max(0, ActualWidth - clampedWidth - 12);
        _viewModel.MusicWidgetX = Math.Clamp(desiredX, 0, maxX);
        _viewModel.MusicWidgetWidth = clampedWidth;
        _viewModel.MusicWidgetHeight = clampedHeight;
        ClampMusicWidgetToBounds();

        e.Handled = true;
    }

    private void MusicWidgetResizeHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is UIElement element && element.IsMouseCaptured)
            element.ReleaseMouseCapture();

        _isResizingMusicWidget = false;
    }

    private void MusicWidgetResizeRightHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isResizingMusicWidget = true;
        _musicWidgetResizeStart = e.GetPosition(this);
        _musicWidgetResizeStartX = _viewModel.MusicWidgetX;
        _musicWidgetResizeStartWidth = _viewModel.MusicWidgetWidth;
        _musicWidgetResizeStartHeight = _viewModel.MusicWidgetHeight;

        if (sender is UIElement element)
            element.CaptureMouse();

        e.Handled = true;
    }

    private void MusicWidgetResizeRightHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isResizingMusicWidget)
            return;

        if (sender is not UIElement element || !element.IsMouseCaptured)
            return;

        var pos = e.GetPosition(this);
        double dx = pos.X - _musicWidgetResizeStart.X;
        double dy = pos.Y - _musicWidgetResizeStart.Y;

        // Bottom-right handle: the left edge stays anchored while width and height follow the mouse.
        double maxWidthByBounds = Math.Min(
            Models.DeckProfile.MaxMusicWidgetWidth,
            Math.Max(Models.DeckProfile.MinMusicWidgetWidth, ActualWidth - _musicWidgetResizeStartX - 12));
        double clampedWidth = Math.Clamp(
            _musicWidgetResizeStartWidth + dx,
            Models.DeckProfile.MinMusicWidgetWidth,
            maxWidthByBounds);

        double maxHeightByBounds = Math.Min(
            Models.DeckProfile.MaxMusicWidgetHeight,
            Math.Max(Models.DeckProfile.MinMusicWidgetHeight, ActualHeight - _viewModel.MusicWidgetY - 12));
        double clampedHeight = Math.Clamp(
            _musicWidgetResizeStartHeight + dy,
            Models.DeckProfile.MinMusicWidgetHeight,
            maxHeightByBounds);

        _viewModel.MusicWidgetWidth = clampedWidth;
        _viewModel.MusicWidgetHeight = clampedHeight;
        ClampMusicWidgetToBounds();

        e.Handled = true;
    }

    private void MusicWidgetResizeRightHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is UIElement element && element.IsMouseCaptured)
            element.ReleaseMouseCapture();

        _isResizingMusicWidget = false;
    }

    /// <summary>
    /// Puts the caret in the writing box the moment the widget appears, so showing
    /// it and typing is one step rather than two.
    /// </summary>
    private void TextHelperInput_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not System.Windows.Controls.TextBox textBox || !textBox.IsVisible)
            return;

        FocusTextHelperInput(textBox);
    }

    private void FocusTextHelperInput(System.Windows.Controls.TextBox textBox)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (!textBox.IsVisible)
                return;

            textBox.Focus();
            textBox.CaretIndex = textBox.Text.Length;
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    private void TextHelperHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingTextHelper = true;
        _textHelperDragStart = e.GetPosition(this);
        _textHelperStartX = _viewModel.TextHelperX;
        _textHelperStartY = _viewModel.TextHelperY;

        if (sender is UIElement element)
            element.CaptureMouse();

        e.Handled = true;
    }

    private void TextHelperHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingTextHelper)
            return;

        if (sender is not UIElement element || !element.IsMouseCaptured)
            return;

        var pos = e.GetPosition(this);
        double dx = pos.X - _textHelperDragStart.X;
        double dy = pos.Y - _textHelperDragStart.Y;

        UpdateTextHelperPosition(_textHelperStartX + dx, _textHelperStartY + dy);
        e.Handled = true;
    }

    private void TextHelperHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is UIElement element && element.IsMouseCaptured)
            element.ReleaseMouseCapture();

        _isDraggingTextHelper = false;
    }

    private void UpdateTextHelperPosition(double desiredX, double desiredY)
    {
        double panelWidth = TextHelperPanel.ActualWidth > 1 ? TextHelperPanel.ActualWidth : _viewModel.TextHelperWidth;
        double panelHeight = TextHelperPanel.ActualHeight > 1 ? TextHelperPanel.ActualHeight : _viewModel.TextHelperHeight;

        double maxX = Math.Max(0, ActualWidth - panelWidth - 12);
        double maxY = Math.Max(0, ActualHeight - panelHeight - 12);
        double minY = Math.Min(42, maxY);

        _viewModel.TextHelperX = Math.Clamp(desiredX, 0, maxX);
        _viewModel.TextHelperY = Math.Clamp(desiredY, minY, maxY);
    }

    private void ClampTextHelperToBounds()
    {
        UpdateTextHelperPosition(_viewModel.TextHelperX, _viewModel.TextHelperY);
    }

    private void TextHelperResizeHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isResizingTextHelper = true;
        _textHelperResizeStart = e.GetPosition(this);
        _textHelperResizeStartX = _viewModel.TextHelperX;
        _textHelperResizeStartWidth = _viewModel.TextHelperWidth;
        _textHelperResizeStartHeight = _viewModel.TextHelperHeight;

        if (sender is UIElement element)
            element.CaptureMouse();

        e.Handled = true;
    }

    private void TextHelperResizeHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isResizingTextHelper)
            return;

        if (sender is not UIElement element || !element.IsMouseCaptured)
            return;

        var pos = e.GetPosition(this);
        double dx = pos.X - _textHelperResizeStart.X;
        double dy = pos.Y - _textHelperResizeStart.Y;

        // Bottom-left handle: the left edge follows the mouse while the right edge stays anchored.
        double rightEdge = Math.Min(_textHelperResizeStartX + _textHelperResizeStartWidth, ActualWidth - 12);
        double maxWidthByRightEdge = Math.Max(
            Models.DeckProfile.MinTextHelperWidth,
            Math.Min(Models.DeckProfile.MaxTextHelperWidth, rightEdge));
        double clampedWidth = Math.Clamp(
            _textHelperResizeStartWidth - dx,
            Models.DeckProfile.MinTextHelperWidth,
            maxWidthByRightEdge);

        double maxHeightByBounds = Math.Min(
            Models.DeckProfile.MaxTextHelperHeight,
            Math.Max(Models.DeckProfile.MinTextHelperHeight, ActualHeight - _viewModel.TextHelperY - 12));
        double clampedHeight = Math.Clamp(
            _textHelperResizeStartHeight + dy,
            Models.DeckProfile.MinTextHelperHeight,
            maxHeightByBounds);

        double desiredX = rightEdge - clampedWidth;
        double maxX = Math.Max(0, ActualWidth - clampedWidth - 12);
        _viewModel.TextHelperX = Math.Clamp(desiredX, 0, maxX);
        _viewModel.TextHelperWidth = clampedWidth;
        _viewModel.TextHelperHeight = clampedHeight;
        ClampTextHelperToBounds();

        e.Handled = true;
    }

    private void TextHelperResizeHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is UIElement element && element.IsMouseCaptured)
            element.ReleaseMouseCapture();

        _isResizingTextHelper = false;
    }

    private void TextHelperResizeRightHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        => TextHelperResizeHandle_MouseLeftButtonDown(sender, e);

    private void TextHelperResizeRightHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isResizingTextHelper)
            return;

        if (sender is not UIElement element || !element.IsMouseCaptured)
            return;

        var pos = e.GetPosition(this);
        double dx = pos.X - _textHelperResizeStart.X;
        double dy = pos.Y - _textHelperResizeStart.Y;

        // Bottom-right handle: the left edge stays anchored while width and height follow the mouse.
        double maxWidthByBounds = Math.Min(
            Models.DeckProfile.MaxTextHelperWidth,
            Math.Max(Models.DeckProfile.MinTextHelperWidth, ActualWidth - _textHelperResizeStartX - 12));
        double clampedWidth = Math.Clamp(
            _textHelperResizeStartWidth + dx,
            Models.DeckProfile.MinTextHelperWidth,
            maxWidthByBounds);

        double maxHeightByBounds = Math.Min(
            Models.DeckProfile.MaxTextHelperHeight,
            Math.Max(Models.DeckProfile.MinTextHelperHeight, ActualHeight - _viewModel.TextHelperY - 12));
        double clampedHeight = Math.Clamp(
            _textHelperResizeStartHeight + dy,
            Models.DeckProfile.MinTextHelperHeight,
            maxHeightByBounds);

        _viewModel.TextHelperWidth = clampedWidth;
        _viewModel.TextHelperHeight = clampedHeight;
        ClampTextHelperToBounds();

        e.Handled = true;
    }

    private void TextHelperResizeRightHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        => TextHelperResizeHandle_MouseLeftButtonUp(sender, e);

    /// <summary>
    /// Opens a source behind a quick answer in the default browser. The URL comes from a
    /// search result rather than from the user, so only absolute http(s) links are handed
    /// to the shell — anything else would let a crafted result launch something local.
    /// </summary>
    private void AnswerSource_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string url })
            return;

        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? parsed)
            || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
        {
            AppDiagnostics.Warning($"Refused to open a quick answer source that is not an http(s) link: '{url}'.");
            return;
        }

        try
        {
            ShellLauncher.Open(parsed.AbsoluteUri);
        }
        catch (Exception ex)
        {
            AppDiagnostics.Warning($"Could not open the quick answer source '{parsed.AbsoluteUri}'.", ex);
        }
    }

    private void MusicWidget_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(MusicWidgetViewModel.PositionSeconds)
            or nameof(MusicWidgetViewModel.DurationSeconds)))
        {
            return;
        }

        if (_isDraggingMusicSeek)
            return;

        var widget = _viewModel.MusicWidget;
        _isUpdatingMusicSeekSlider = true;
        try
        {
            MusicSeekSlider.Maximum = Math.Max(1, widget.DurationSeconds);
            MusicSeekSlider.Value = Math.Clamp(widget.PositionSeconds, 0, MusicSeekSlider.Maximum);
            MusicSeekSlider.IsEnabled = widget.DurationSeconds > 0;
        }
        finally
        {
            _isUpdatingMusicSeekSlider = false;
        }
    }

    private void MusicSeek_DragStarted(object sender, System.Windows.Controls.Primitives.DragStartedEventArgs e)
    {
        _isDraggingMusicSeek = true;
        _viewModel.MusicWidget.IsSeekDragging = true;
    }

    private void MusicSeek_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
    {
        _isDraggingMusicSeek = false;
        _viewModel.MusicWidget.IsSeekDragging = false;
        _ = _viewModel.MusicWidget.SeekToAsync(MusicSeekSlider.Value);
    }

    private void MusicSeekSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        // Only direct clicks on the track (IsMoveToPointEnabled) should seek here;
        // programmatic updates and thumb drags are handled elsewhere.
        if (_isUpdatingMusicSeekSlider || _isDraggingMusicSeek)
            return;

        _ = _viewModel.MusicWidget.SeekToAsync(e.NewValue);
    }

    private void MusicDelayOption_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string tag })
            _viewModel.MusicWidget.SetDelayedStartSecondsCommand.Execute(tag);

        MusicDelayMenuToggle.IsChecked = false;
    }

    private void MusicTrackRow_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: MusicTrackItemViewModel track })
            return;

        if (e.ClickCount >= 2)
        {
            _viewModel.MusicWidget.PlayTrackCommand.Execute(track);
            e.Handled = true;
            return;
        }

        _viewModel.MusicWidget.ToggleTrackSelectionCommand.Execute(track);
    }

    private void TextHelperAction_Click(object sender, RoutedEventArgs e)
    {
        RunTextHelperAction();
    }

    /// <summary>
    /// Ctrl+Alt+Enter (AltGr+Enter on Nordic layouts) sends. Handled here rather than
    /// as a KeyBinding because the send needs this window, and InputBindings sit
    /// outside the visual tree so they cannot bind to it.
    /// </summary>
    private void TextHelperInput_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Return || Keyboard.Modifiers != (ModifierKeys.Control | ModifierKeys.Alt))
            return;

        e.Handled = true;
        RunTextHelperAction();
    }

    private void RunTextHelperAction()
    {
        if (!_viewModel.HasTextHelperAction || !_viewModel.TextHelperWidget.HasText)
            return;

        HandOffToPreviousWindow();
        _viewModel.ExecuteTextHelperAction();
    }

    private void QuickTextAction_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: OverlayQuickTextSessionItemViewModel item })
            return;

        string itemText = item.SessionText;
        if (string.IsNullOrWhiteSpace(itemText))
            return;

        HandOffToPreviousWindow();
        _viewModel.ExecuteQuickTextAction(itemText);
    }

    private void StartInlineTitleEdit(StickyNoteViewModel note)
    {
        note.IsEditingTitle = true;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            var editor = FindDescendant(this,
                static tb => tb.Tag is string tag && tag == "StickyNoteTitleEditor",
                note);

            if (editor == null)
                return;

            editor.Focus();
            editor.SelectAll();
        }), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void FocusQuickTextInlineEditor(OverlayQuickTextSessionItemViewModel item)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            var editor = FindDescendant(this,
                static tb => tb.Tag is string tag && tag == "QuickTextInlineEditor",
                item);

            if (editor == null)
                return;

            editor.Focus();
            editor.CaretIndex = editor.Text.Length;
        }), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void RebuildOverlayQuickTextItems()
    {
        foreach (var existing in OverlayQuickTextItems)
            existing.PropertyChanged -= OverlayQuickTextItem_PropertyChanged;

        OverlayQuickTextItems.Clear();

        string query = OverlayQuickTextSearchQuery.Trim();
        bool hasQuery = !string.IsNullOrWhiteSpace(query);
        var categoriesById = _viewModel.Profile.QuickTextCategories
            .GroupBy(category => category.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        foreach (var sourceItem in _viewModel.Profile.QuickTextItems)
        {
            string sessionText = _quickTextSessionOverrides.TryGetValue(sourceItem.Id, out var overrideText)
                ? overrideText
                : sourceItem.Text;
            string categoryName = string.Join(", ", sourceItem.CategoryIds.Select(id =>
            {
                if (!categoriesById.TryGetValue(id, out var category))
                    return string.Empty;

                return category.Name;
            }).Where(label => !string.IsNullOrWhiteSpace(label)));

            bool matchesSelectedTag = _overlaySelectedQuickTextCategoryIds.Count == 0
                || sourceItem.CategoryIds.Any(_overlaySelectedQuickTextCategoryIds.Contains);
            if (!hasQuery && (!sourceItem.HasCollection(OverlaySelectedQuickTextCollectionId) || !matchesSelectedTag))
                continue;

            if (hasQuery
                && !sessionText.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !categoryName.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var sessionItem = new OverlayQuickTextSessionItemViewModel(sourceItem.Id, sessionText, categoryName)
            {
                IsEditing = _quickTextEditingIds.Contains(sourceItem.Id)
            };

            sessionItem.PropertyChanged += OverlayQuickTextItem_PropertyChanged;
            OverlayQuickTextItems.Add(sessionItem);
        }

        HasOverlayQuickTextItems = OverlayQuickTextItems.Count > 0;
    }

    private void InitializeOverlayQuickTextFilters()
    {
        string collectionId = _viewModel.Profile.ActiveQuickTextCollectionId;
        if (string.IsNullOrWhiteSpace(collectionId)
            || !_viewModel.Profile.QuickTextCollections.Any(collection => string.Equals(collection.Id, collectionId, StringComparison.Ordinal)))
        {
            collectionId = _viewModel.Profile.QuickTextCollections.FirstOrDefault()?.Id ?? string.Empty;
        }

        _overlaySelectedQuickTextCategoryIds.Clear();
        string activeTagId = _viewModel.Profile.ActiveQuickTextCategoryId;
        if (!string.IsNullOrWhiteSpace(activeTagId))
            _overlaySelectedQuickTextCategoryIds.Add(activeTagId);

        OverlaySelectedQuickTextCollectionId = collectionId;
        RebuildOverlayQuickTextCategories();
    }

    private void RebuildOverlayQuickTextCategories()
    {
        var relevantTagIds = _viewModel.Profile.QuickTextItems
            .Where(item => item.HasCollection(OverlaySelectedQuickTextCollectionId))
            .SelectMany(item => item.CategoryIds)
            .ToHashSet(StringComparer.Ordinal);

        _overlaySelectedQuickTextCategoryIds.RemoveWhere(id => !relevantTagIds.Contains(id));
        OverlayQuickTextCategories.Clear();
        foreach (var category in _viewModel.Profile.QuickTextCategories.Where(category => relevantTagIds.Contains(category.Id)))
        {
            OverlayQuickTextCategories.Add(new QuickTextTagAssignmentViewModel(
                category,
                _overlaySelectedQuickTextCategoryIds.Contains(category.Id),
                (changedCategory, isSelected) =>
                {
                    if (isSelected)
                        _overlaySelectedQuickTextCategoryIds.Add(changedCategory.Id);
                    else
                        _overlaySelectedQuickTextCategoryIds.Remove(changedCategory.Id);

                    RebuildOverlayQuickTextItems();
                }));
        }
    }

    private void OverlayQuickTextItem_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not OverlayQuickTextSessionItemViewModel sessionItem)
            return;

        if (e.PropertyName == nameof(OverlayQuickTextSessionItemViewModel.SessionText))
        {
            _quickTextSessionOverrides[sessionItem.Id] = sessionItem.SessionText;
        }
        else if (e.PropertyName == nameof(OverlayQuickTextSessionItemViewModel.IsEditing))
        {
            if (sessionItem.IsEditing)
                _quickTextEditingIds.Add(sessionItem.Id);
            else
                _quickTextEditingIds.Remove(sessionItem.Id);
        }
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.TextHelperHeight)
            or nameof(MainViewModel.TextHelperWidth)
            && !_isResizingTextHelper)
        {
            // The widget can grow without the user dragging it — making room for the first
            // answer does exactly that — and a widget already near an edge would otherwise
            // grow straight off the screen. Queued so the panel has been laid out at its
            // new size before the new bounds are worked out. A drag is excluded because
            // the resize handlers clamp as they go, and this would queue another one per
            // mouse move on top of that.
            Dispatcher.BeginInvoke(
                new Action(ClampTextHelperToBounds),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }

        if (e.PropertyName is nameof(MainViewModel.QuickTextCollections)
            or nameof(MainViewModel.QuickTextCategories))
        {
            if (!_viewModel.Profile.QuickTextCollections.Any(collection =>
                string.Equals(collection.Id, OverlaySelectedQuickTextCollectionId, StringComparison.Ordinal)))
            {
                InitializeOverlayQuickTextFilters();
            }
            else
            {
                RebuildOverlayQuickTextCategories();
                RebuildOverlayQuickTextItems();
            }
        }
        else if (e.PropertyName == nameof(MainViewModel.QuickTextItems))
        {
            RebuildOverlayQuickTextCategories();
            RebuildOverlayQuickTextItems();
        }

        if (e.PropertyName is nameof(MainViewModel.QuickTextItems)
            or nameof(MainViewModel.QuickTextPanelWidth)
            or nameof(MainViewModel.QuickTextPanelHeight)
            or nameof(MainViewModel.QuickTextFontSize))
        {
            Dispatcher.BeginInvoke(new Action(ClampQuickTextPanelToBounds), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        if (e.PropertyName is nameof(MainViewModel.MusicWidgetVisible)
            or nameof(MainViewModel.MusicWidgetMinimized)
            or nameof(MainViewModel.MusicWidgetWidth)
            or nameof(MainViewModel.MusicWidgetHeight))
        {
            Dispatcher.BeginInvoke(new Action(ClampMusicWidgetToBounds), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private static System.Windows.Controls.TextBox? FindDescendant(
        DependencyObject root,
        Func<System.Windows.Controls.TextBox, bool> predicate,
        object dataContext)
    {
        int childrenCount = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < childrenCount; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);

            if (child is System.Windows.Controls.TextBox textBox
                && ReferenceEquals(textBox.DataContext, dataContext)
                && predicate(textBox))
            {
                return textBox;
            }

            var nested = FindDescendant(child, predicate, dataContext);
            if (nested != null)
                return nested;
        }

        return null;
    }

    protected override void OnClosed(EventArgs e)
    {
        _gamepadTimer.Stop();
        _gamepadTimer.Tick -= GamepadTimer_Tick;
        _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
        _viewModel.MusicWidget.PropertyChanged -= MusicWidget_PropertyChanged;

        foreach (var item in OverlayQuickTextItems)
            item.PropertyChanged -= OverlayQuickTextItem_PropertyChanged;

        base.OnClosed(e);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (_viewModel.IsOverlayOpen && IsVisible)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (IsVisible)
                {
                    OverlayInterop.MakeTopmost(this);
                }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }
    }
}
