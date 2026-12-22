using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StreamDecky.Models;
using StreamDecky.Services;

namespace StreamDecky.ViewModels;

public partial class MainViewModel
{
    /// <summary>
    /// Suggestions for the editable font box: wide, open shapes with distinct
    /// letterforms, all shipped with Windows so they always resolve.
    /// </summary>
    public IReadOnlyList<string> TextHelperFontOptions { get; } = new[]
    {
        "Verdana",
        "Tahoma",
        "Segoe UI",
        "Arial",
        "Comic Sans MS",
        "Trebuchet MS",
        "Consolas"
    };

    /// <summary>
    /// How tall the widget has to be before an answer and its sources fit under the
    /// writing box without squeezing it down to a couple of lines.
    /// </summary>
    private const double MinTextHelperHeightForAnswer = 460;

    private TextHelperWidgetViewModel? _textHelperWidget;

    /// <summary>Created lazily so sessions that never open the widget pay no HttpClient cost.</summary>
    public TextHelperWidgetViewModel TextHelperWidget => _textHelperWidget ??= CreateTextHelperWidget();

    private TextHelperWidgetViewModel CreateTextHelperWidget()
    {
        var widget = new TextHelperWidgetViewModel(_appSettingsService, SpellCheckService, QuickAnswerService);
        widget.AnswerShown += (_, _) => GrowTextHelperForAnswer();
        return widget;
    }

    /// <summary>
    /// Makes room for the first answer, once. A widget the user sized for one line of
    /// text has nowhere to show one, and an answer crushed into 40 pixels is worse than
    /// a panel that grew a little. Only ever grows, never shrinks: once the user has
    /// resized it themselves, the size is theirs.
    /// </summary>
    private void GrowTextHelperForAnswer()
    {
        if (TextHelperHeight >= MinTextHelperHeightForAnswer)
            return;

        TextHelperHeight = Math.Min(MinTextHelperHeightForAnswer, DeckProfile.MaxTextHelperHeight);
    }

    /// <summary>
    /// The DeepSeek key lives in app-settings.json rather than the profile, so it is
    /// never carried along by a profile export.
    /// </summary>
    public string DeepSeekApiKey
    {
        get => _appSettingsService.DeepSeekApiKey;
        set
        {
            if (string.Equals(_appSettingsService.DeepSeekApiKey, value?.Trim() ?? string.Empty, StringComparison.Ordinal))
                return;

            bool stored = _appSettingsService.TrySetDeepSeekApiKey(value, out string? error);

            OnPropertyChanged();
            OnPropertyChanged(nameof(HasDeepSeekApiKey));

            // A protection failure is the one case where the key silently would not be
            // there next time, so it is reported in the same place as the key test.
            IsDeepSeekTestError = !stored;
            DeepSeekTestStatus = stored ? string.Empty : error ?? string.Empty;

            TestDeepSeekConnectionCommand.NotifyCanExecuteChanged();
            _textHelperWidget?.Refresh();
        }
    }

    public bool HasDeepSeekApiKey => _appSettingsService.HasDeepSeekApiKey;

    public string DeepSeekModel
    {
        get => _appSettingsService.DeepSeekModel;
        set
        {
            if (string.Equals(_appSettingsService.DeepSeekModel, value, StringComparison.Ordinal))
                return;

            _appSettingsService.DeepSeekModel = value;
            OnPropertyChanged();
        }
    }

    public string SpellCheckPrompt
    {
        get => _appSettingsService.SpellCheckPrompt;
        set
        {
            if (string.Equals(_appSettingsService.SpellCheckPrompt, value, StringComparison.Ordinal))
                return;

            _appSettingsService.SpellCheckPrompt = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsSpellCheckPromptCustomised));
        }
    }

    /// <summary>Labels for the thinking picker, mapped to the API values in <see cref="AppSettings.ThinkingLevels"/>.</summary>
    public IReadOnlyList<string> SpellCheckThinkingOptions { get; } = new[]
    {
        "Off — fastest",
        "Low",
        "High",
        "Max"
    };

    public string SelectedSpellCheckThinkingOption
    {
        get
        {
            int index = AppSettings.ThinkingLevels.ToList().IndexOf(_appSettingsService.SpellCheckThinking);
            return SpellCheckThinkingOptions[index < 0 ? 0 : index];
        }
        set
        {
            int index = SpellCheckThinkingOptions.ToList().IndexOf(value);
            string level = index < 0 ? AppSettings.ThinkingDisabled : AppSettings.ThinkingLevels[index];
            if (string.Equals(_appSettingsService.SpellCheckThinking, level, StringComparison.Ordinal))
                return;

            _appSettingsService.SpellCheckThinking = level;
            OnPropertyChanged();
        }
    }

    public bool IsSpellCheckPromptCustomised =>
        !string.Equals(SpellCheckPrompt, AppSettings.DefaultSpellCheckPrompt, StringComparison.Ordinal);

    [RelayCommand]
    private void ResetSpellCheckPrompt()
    {
        SpellCheckPrompt = AppSettings.DefaultSpellCheckPrompt;
        OnPropertyChanged(nameof(SpellCheckPrompt));
    }

    /// <summary>
    /// The Brave Search key, stored beside the DeepSeek one and kept out of profiles for
    /// the same reason.
    /// </summary>
    public string BraveApiKey
    {
        get => _appSettingsService.BraveApiKey;
        set
        {
            if (string.Equals(_appSettingsService.BraveApiKey, value?.Trim() ?? string.Empty, StringComparison.Ordinal))
                return;

            bool stored = _appSettingsService.TrySetBraveApiKey(value, out string? error);

            OnPropertyChanged();
            OnPropertyChanged(nameof(HasBraveApiKey));

            IsBraveTestError = !stored;
            BraveTestStatus = stored ? string.Empty : error ?? string.Empty;

            TestBraveConnectionCommand.NotifyCanExecuteChanged();
            _textHelperWidget?.Refresh();
        }
    }

    public bool HasBraveApiKey => _appSettingsService.HasBraveApiKey;

    /// <summary>Labels for the search mode picker, mapped to <see cref="AppSettings.SearchModes"/>.</summary>
    public IReadOnlyList<string> QuickAnswerSearchModeOptions { get; } = new[]
    {
        "Let the model decide",
        "Always search",
        "Never search"
    };

    public string SelectedQuickAnswerSearchModeOption
    {
        get
        {
            int index = AppSettings.SearchModes.ToList().IndexOf(_appSettingsService.QuickAnswerSearchMode);
            return QuickAnswerSearchModeOptions[index < 0 ? 0 : index];
        }
        set
        {
            int index = QuickAnswerSearchModeOptions.ToList().IndexOf(value);
            string mode = index < 0 ? AppSettings.SearchModeAuto : AppSettings.SearchModes[index];
            if (string.Equals(_appSettingsService.QuickAnswerSearchMode, mode, StringComparison.Ordinal))
                return;

            _appSettingsService.QuickAnswerSearchMode = mode;
            OnPropertyChanged();
            _textHelperWidget?.Refresh();
        }
    }

    public string SelectedQuickAnswerThinkingOption
    {
        get
        {
            int index = AppSettings.ThinkingLevels.ToList().IndexOf(_appSettingsService.QuickAnswerThinking);
            return SpellCheckThinkingOptions[index < 0 ? 0 : index];
        }
        set
        {
            int index = SpellCheckThinkingOptions.ToList().IndexOf(value);
            string level = index < 0 ? AppSettings.DefaultQuickAnswerThinking : AppSettings.ThinkingLevels[index];
            if (string.Equals(_appSettingsService.QuickAnswerThinking, level, StringComparison.Ordinal))
                return;

            _appSettingsService.QuickAnswerThinking = level;
            OnPropertyChanged();
        }
    }

    public string QuickAnswerPrompt
    {
        get => _appSettingsService.QuickAnswerPrompt;
        set
        {
            if (string.Equals(_appSettingsService.QuickAnswerPrompt, value, StringComparison.Ordinal))
                return;

            _appSettingsService.QuickAnswerPrompt = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsQuickAnswerPromptCustomised));
        }
    }

    public bool IsQuickAnswerPromptCustomised =>
        !string.Equals(QuickAnswerPrompt, AppSettings.DefaultQuickAnswerPrompt, StringComparison.Ordinal);

    [RelayCommand]
    private void ResetQuickAnswerPrompt()
    {
        QuickAnswerPrompt = AppSettings.DefaultQuickAnswerPrompt;
        OnPropertyChanged(nameof(QuickAnswerPrompt));
    }

    [RelayCommand(CanExecute = nameof(CanTestBraveConnection))]
    private async Task TestBraveConnectionAsync()
    {
        IsBraveTestRunning = true;
        IsBraveTestError = false;
        BraveTestStatus = "Contacting Brave Search…";

        try
        {
            WebSearchResult result = await BraveSearchService
                .SearchAsync("streamdecky", _appSettingsService.BraveApiKey)
                .ConfigureAwait(true);

            IsBraveTestError = !result.Success;
            BraveTestStatus = result.Success
                ? $"Works. Brave returned {result.Hits.Count} result{(result.Hits.Count == 1 ? string.Empty : "s")}."
                : result.ErrorMessage ?? "The test failed.";
        }
        finally
        {
            IsBraveTestRunning = false;
        }
    }

    private bool CanTestBraveConnection() => !IsBraveTestRunning && HasBraveApiKey;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TestBraveConnectionCommand))]
    private bool _isBraveTestRunning;

    [ObservableProperty]
    private string _braveTestStatus = string.Empty;

    [ObservableProperty]
    private bool _isBraveTestError;

    [RelayCommand(CanExecute = nameof(CanTestDeepSeekConnection))]
    private async Task TestDeepSeekConnectionAsync()
    {
        IsDeepSeekTestRunning = true;
        IsDeepSeekTestError = false;
        DeepSeekTestStatus = "Contacting DeepSeek…";

        try
        {
            SpellCheckResult result = await SpellCheckService.CorrectAsync(
                "this is a smal test setnence",
                _appSettingsService.DeepSeekApiKey,
                _appSettingsService.DeepSeekModel,
                _appSettingsService.SpellCheckPrompt,
                _appSettingsService.SpellCheckThinking).ConfigureAwait(true);

            IsDeepSeekTestError = !result.Success;
            DeepSeekTestStatus = result.Success
                ? $"Works. DeepSeek answered: “{result.Text}”"
                : result.ErrorMessage ?? "The test failed.";
        }
        finally
        {
            IsDeepSeekTestRunning = false;
        }
    }

    private bool CanTestDeepSeekConnection() => !IsDeepSeekTestRunning && HasDeepSeekApiKey;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TestDeepSeekConnectionCommand))]
    private bool _isDeepSeekTestRunning;

    [ObservableProperty]
    private string _deepSeekTestStatus = string.Empty;

    [ObservableProperty]
    private bool _isDeepSeekTestError;

    public bool TextHelperVisible
    {
        get => _profile.TextHelperVisible;
        set
        {
            if (_profile.TextHelperVisible == value)
                return;

            _profile.TextHelperVisible = value;
            OnPropertyChanged();
            ScheduleAutoSave();

            if (value)
                TextHelperWidget.Refresh();
        }
    }

    public double TextHelperX
    {
        get => _profile.TextHelperX;
        set
        {
            double clamped = Math.Max(0, value);
            if (Math.Abs(_profile.TextHelperX - clamped) < 0.001)
                return;

            _profile.TextHelperX = clamped;
            OnPropertyChanged();
            ScheduleAutoSave();
        }
    }

    public double TextHelperY
    {
        get => _profile.TextHelperY;
        set
        {
            double clamped = Math.Max(0, value);
            if (Math.Abs(_profile.TextHelperY - clamped) < 0.001)
                return;

            _profile.TextHelperY = clamped;
            OnPropertyChanged();
            ScheduleAutoSave();
        }
    }

    public double TextHelperWidth
    {
        get => _profile.TextHelperWidth;
        set
        {
            double clamped = Math.Clamp(value, DeckProfile.MinTextHelperWidth, DeckProfile.MaxTextHelperWidth);
            if (Math.Abs(_profile.TextHelperWidth - clamped) < 0.001)
                return;

            _profile.TextHelperWidth = clamped;
            OnPropertyChanged();
            ScheduleAutoSave();
        }
    }

    public double TextHelperHeight
    {
        get => _profile.TextHelperHeight;
        set
        {
            double clamped = Math.Clamp(value, DeckProfile.MinTextHelperHeight, DeckProfile.MaxTextHelperHeight);
            if (Math.Abs(_profile.TextHelperHeight - clamped) < 0.001)
                return;

            _profile.TextHelperHeight = clamped;
            OnPropertyChanged();
            ScheduleAutoSave();
        }
    }

    /// <summary>
    /// Off-white reads easier for most people with dyslexia, but it stands out hard
    /// against a dark overlay, so the dark variant is one click away.
    /// </summary>
    public bool TextHelperDarkTextArea
    {
        get => _profile.TextHelperDarkTextArea;
        set
        {
            if (_profile.TextHelperDarkTextArea == value)
                return;

            _profile.TextHelperDarkTextArea = value;
            OnPropertyChanged();
            ScheduleAutoSave();
        }
    }

    public string TextHelperFontFamily
    {
        get => _profile.TextHelperFontFamily;
        set
        {
            string family = string.IsNullOrWhiteSpace(value) ? DeckProfile.DefaultTextHelperFontFamily : value;
            if (string.Equals(_profile.TextHelperFontFamily, family, StringComparison.Ordinal))
                return;

            _profile.TextHelperFontFamily = family;
            OnPropertyChanged();
            ScheduleAutoSave();
        }
    }

    public double TextHelperFontSize
    {
        get => _profile.TextHelperFontSize;
        set
        {
            double clamped = Math.Clamp(value, DeckProfile.MinTextHelperFontSize, DeckProfile.MaxTextHelperFontSize);
            if (Math.Abs(_profile.TextHelperFontSize - clamped) < 0.001)
                return;

            _profile.TextHelperFontSize = clamped;
            OnPropertyChanged();
            ScheduleAutoSave();
        }
    }

    /// <summary>
    /// Steps run with the text in the box, like the clipboard action but for what the
    /// user just wrote or had corrected. Typical use: open a game chat, type a command
    /// prefix plus the text, press Enter.
    /// </summary>
    public ObservableCollection<ActionStep> TextHelperActionSteps { get; private set; } = new();

    public bool HasTextHelperAction => _profile.TextHelperActionSteps.Count > 0;

    private void LoadTextHelperActionSteps()
    {
        TextHelperActionSteps.CollectionChanged -= OnTextHelperActionStepsCollectionChanged;

        foreach (var step in TextHelperActionSteps)
            step.PropertyChanged -= OnTextHelperActionStepPropertyChanged;

        TextHelperActionSteps = new ObservableCollection<ActionStep>(_profile.TextHelperActionSteps);
        TextHelperActionSteps.CollectionChanged += OnTextHelperActionStepsCollectionChanged;

        foreach (var step in TextHelperActionSteps)
            step.PropertyChanged += OnTextHelperActionStepPropertyChanged;

        OnPropertyChanged(nameof(TextHelperActionSteps));
        OnPropertyChanged(nameof(HasTextHelperAction));
    }

    private void OnTextHelperActionStepsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        _profile.TextHelperActionSteps.Clear();
        foreach (var step in TextHelperActionSteps)
            _profile.TextHelperActionSteps.Add(step);

        if (e.OldItems != null)
            foreach (var item in e.OldItems.OfType<ActionStep>())
                item.PropertyChanged -= OnTextHelperActionStepPropertyChanged;

        if (e.NewItems != null)
            foreach (var item in e.NewItems.OfType<ActionStep>())
                item.PropertyChanged += OnTextHelperActionStepPropertyChanged;

        OnPropertyChanged(nameof(HasTextHelperAction));
        ScheduleAutoSave();
    }

    private void OnTextHelperActionStepPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        ScheduleAutoSave();
    }

    [RelayCommand]
    private void AddTextHelperActionStep()
    {
        TextHelperActionSteps.Add(new ActionStep());
    }

    [RelayCommand]
    private void RemoveTextHelperActionStep(ActionStep? step)
    {
        if (step != null)
            TextHelperActionSteps.Remove(step);
    }

    [RelayCommand]
    private void MoveTextHelperActionStepUp(ActionStep? step)
    {
        if (step == null)
            return;

        int index = TextHelperActionSteps.IndexOf(step);
        if (index > 0)
            TextHelperActionSteps.Move(index, index - 1);
    }

    [RelayCommand]
    private void MoveTextHelperActionStepDown(ActionStep? step)
    {
        if (step == null)
            return;

        int index = TextHelperActionSteps.IndexOf(step);
        if (index >= 0 && index < TextHelperActionSteps.Count - 1)
            TextHelperActionSteps.Move(index, index + 1);
    }

    public void ExecuteTextHelperAction()
    {
        string text = TextHelperWidget.Text.Trim();
        if (string.IsNullOrWhiteSpace(text) || _profile.TextHelperActionSteps.Count == 0)
            return;

        _multiActionService.ExecuteWithItemText(_profile.TextHelperActionSteps, text, InputTarget, NaturalTypingEnabled);
    }

    [RelayCommand]
    private void ToggleTextHelper()
    {
        TextHelperVisible = !TextHelperVisible;
    }

    [RelayCommand]
    private void HideTextHelper()
    {
        TextHelperVisible = false;
    }

    private void RefreshTextHelperIfVisible()
    {
        if (TextHelperVisible)
            TextHelperWidget.Refresh();
    }
}
