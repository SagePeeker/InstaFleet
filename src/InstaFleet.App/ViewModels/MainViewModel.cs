using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using InstaFleet.App.Controls;
using InstaFleet.App.Infrastructure;
using InstaFleet.App.Services;
using InstaFleet.Core.Models;
using InstaFleet.Core.Security;
using InstaFleet.Core.Services;

namespace InstaFleet.App.ViewModels;

public enum NavPage
{
    Overview,
    Accounts,
    BulkPublisher,
    BulkEdit,
    JobMonitor,
    Interactions,
    Settings
}

public sealed class SelectableAccountItem : ObservableObject
{
    public InstagramAccount Account { get; }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                Account.IsSelected = value;
                SelectionChanged?.Invoke();
            }
        }
    }

    public event Action? SelectionChanged;

    public SelectableAccountItem(InstagramAccount account)
    {
        Account = account;
        _isSelected = account.IsSelected;
    }

    public void NotifyStatsUpdated() => OnPropertyChanged(nameof(Account));
}

public sealed class AccountHealthAlert
{
    public string Severity { get; init; } = "Warning";
    public string Title { get; init; } = string.Empty;
    public string Detail { get; init; } = string.Empty;
    public string AccountId { get; init; } = string.Empty;
}

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly AtomicJsonStore _store;
    private readonly WindowsDpapiSecretProtector _protector = new();
    private readonly HttpClient _http;
    private readonly MetaGraphInstagramGateway _liveGateway;
    private readonly DemoInstagramGateway _demoGateway;
    private readonly RoutingInstagramGateway _gateway;
    private readonly AccountService _accountService;
    private readonly WpfOverlayRenderer _overlayRenderer = new();
    private readonly PublishEngine _publishEngine;
    private readonly BulkModerationEngine _moderationEngine;
    private readonly LanSyncServer _lanSyncServer;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _statsTimer;

    private string _activeSyncCode = string.Empty;

    private DatabaseState _state = new();
    private bool _isDirtySaveQueued;
    private readonly object _stateLock = new();

    public MainViewModel()
    {
        _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        _store = new AtomicJsonStore(AtomicJsonStore.DefaultStatePath);
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        _liveGateway = new MetaGraphInstagramGateway(_http, () => _state.Settings);
        _demoGateway = new DemoInstagramGateway(TimeSpan.FromMilliseconds(110));
        _gateway = new RoutingInstagramGateway(_liveGateway, _demoGateway);
        _accountService = new AccountService(_gateway, _protector, () => _state.Settings);

        _publishEngine = new PublishEngine(
            _gateway,
            _protector,
            () => _state.Settings,
            id => _state.Accounts.FirstOrDefault(a => a.Id == id),
            QueueSaveAsync,
            _overlayRenderer,
            _stateLock);

        _moderationEngine = new BulkModerationEngine(
            _gateway,
            _protector,
            id => _state.Accounts.FirstOrDefault(a => a.Id == id));

        _lanSyncServer = new LanSyncServer(
            () => _activeSyncCode,
            HandleIncomingEncryptedSyncAsync,
            msg => _dispatcher.BeginInvoke(() => AddAuditEntryUi(new AuditEntry { Level = AuditLevel.Info, Category = "SyncServer", Message = msg })));

        _publishEngine.CampaignUpdated += OnEngineCampaignUpdated;
        _publishEngine.JobUpdated += OnEngineJobUpdated;
        _publishEngine.AuditLogged += OnAuditLogged;
        _moderationEngine.AuditLogged += OnAuditLogged;

        _statsTimer = new DispatcherTimer(TimeSpan.FromSeconds(2.5), DispatcherPriority.Background, (_, _) => RefreshSystemStats(), _dispatcher);
        _statsTimer.Start();

        WireCommands();
    }

    // ==================== NAVIGATION & SHELL ====================
    private NavPage _activePage = NavPage.Overview;
    public NavPage ActivePage
    {
        get => _activePage;
        set
        {
            if (SetProperty(ref _activePage, value))
            {
                OnPropertyChanged(nameof(IsOverviewPage));
                OnPropertyChanged(nameof(IsAccountsPage));
                OnPropertyChanged(nameof(IsPublisherPage));
                OnPropertyChanged(nameof(IsEditPage));
                OnPropertyChanged(nameof(IsJobMonitorPage));
                OnPropertyChanged(nameof(IsInteractionsPage));
                OnPropertyChanged(nameof(IsSettingsPage));
            }
        }
    }

    public bool IsOverviewPage { get => ActivePage == NavPage.Overview; set { if (value) ActivePage = NavPage.Overview; } }
    public bool IsAccountsPage { get => ActivePage == NavPage.Accounts; set { if (value) ActivePage = NavPage.Accounts; } }
    public bool IsPublisherPage { get => ActivePage == NavPage.BulkPublisher; set { if (value) ActivePage = NavPage.BulkPublisher; } }
    public bool IsEditPage { get => ActivePage == NavPage.BulkEdit; set { if (value) ActivePage = NavPage.BulkEdit; } }
    public bool IsJobMonitorPage { get => ActivePage == NavPage.JobMonitor; set { if (value) ActivePage = NavPage.JobMonitor; } }
    public bool IsInteractionsPage { get => ActivePage == NavPage.Interactions; set { if (value) ActivePage = NavPage.Interactions; } }
    public bool IsSettingsPage { get => ActivePage == NavPage.Settings; set { if (value) ActivePage = NavPage.Settings; } }

    private string _toastMessage = string.Empty;
    public string ToastMessage { get => _toastMessage; set => SetProperty(ref _toastMessage, value); }

    private bool _toastIsError;
    public bool ToastIsError { get => _toastIsError; set => SetProperty(ref _toastIsError, value); }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }

    private string _busyLabel = string.Empty;
    public string BusyLabel { get => _busyLabel; set => SetProperty(ref _busyLabel, value); }

    private string _memoryDisplay = "RAM: —";
    public string MemoryDisplay { get => _memoryDisplay; set => SetProperty(ref _memoryDisplay, value); }

    private string _lastSavedDisplay = "Not saved yet";
    public string LastSavedDisplay { get => _lastSavedDisplay; set => SetProperty(ref _lastSavedDisplay, value); }

    public string StateFilePath => _store.FilePath;
    public int ConnectedAccountCount => _state.Accounts.Count;
    public string ConnectedAccountsPreview
    {
        get
        {
            var names = _state.Accounts.Take(3).Select(a => a.Handle).ToList();
            if (names.Count == 0) return "none yet";
            return _state.Accounts.Count > 3 ? string.Join(", ", names) + $" +{_state.Accounts.Count - 3} more" : string.Join(", ", names);
        }
    }
    public string CurrentAppVersion => System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "2.3.0";
    public string UpgradeSafetyDisplay => $"Upgrades preserve all {_state.Accounts.Count} account(s) separately in state.json (auto-backup before upgrade).";

    public string ModeBadgeText
    {
        get
        {
            var live = _state.Accounts.Count(a => a.Mode == AccountMode.Live);
            return live > 0 ? $"LIVE ({live})" : "NO ACCOUNTS";
        }
    }

    // ==================== BULK EDIT & DRAFTS (SYNCED WITH ANDROID) ====================
    private string _editBioDraft = string.Empty;
    public string EditBioDraft
    {
        get => _editBioDraft;
        set
        {
            if (SetProperty(ref _editBioDraft, value))
                OnPropertyChanged(nameof(EditBioCharCount));
        }
    }
    public string EditBioCharCount => $"{_editBioDraft.Length} / 150";
    private string _editTitleDraft = string.Empty;
    public string EditTitleDraft { get => _editTitleDraft; set => SetProperty(ref _editTitleDraft, value); }
    private string _editMentionsDraft = string.Empty;
    public string EditMentionsDraft { get => _editMentionsDraft; set => SetProperty(ref _editMentionsDraft, value); }
    private string _editHashtagsDraft = string.Empty;
    public string EditHashtagsDraft { get => _editHashtagsDraft; set => SetProperty(ref _editHashtagsDraft, value); }
    private string _editPollQuestion = string.Empty;
    public string EditPollQuestion { get => _editPollQuestion; set => SetProperty(ref _editPollQuestion, value); }
    private string _editPollOptionA = string.Empty;
    public string EditPollOptionA { get => _editPollOptionA; set => SetProperty(ref _editPollOptionA, value); }
    private string _editPollOptionB = string.Empty;
    public string EditPollOptionB { get => _editPollOptionB; set => SetProperty(ref _editPollOptionB, value); }
    private bool _editOnlyNonBlank = true;
    public bool EditOnlyNonBlank { get => _editOnlyNonBlank; set => SetProperty(ref _editOnlyNonBlank, value); }

    // ==================== WINDOWS <-> ANDROID ENCRYPTED SYNC ====================
    public string SyncCodeDisplay => string.IsNullOrEmpty(_activeSyncCode) ? "----" : _activeSyncCode;
    public string SyncLanUrlDisplay => string.Join("  |  ", LanSyncServer.GetLocalLanUrls(_state.Settings.SyncPort));
    public string SyncServerStatusBadge => _lanSyncServer.IsRunning ? "LISTENING" : "STOPPED";
    public string SyncServerButtonLabel => _lanSyncServer.IsRunning ? "Stop Sync Server" : "Start Wi-Fi Sync Server";
    public string LastSyncDisplay => _state.Settings.LastDeviceSyncAt.HasValue
        ? $"Last device sync: {_state.Settings.LastDeviceSyncAt.Value.ToLocalTime():MMM dd HH:mm:ss}"
        : "Not synced with Android yet.";

    // ==================== OVERVIEW & KPIs ====================
    private FleetKpiSnapshot _kpis = new();
    public FleetKpiSnapshot Kpis { get => _kpis; set => SetProperty(ref _kpis, value); }

    private IReadOnlyList<BarDatum> _dailyViewsChart = [];
    public IReadOnlyList<BarDatum> DailyViewsChart { get => _dailyViewsChart; set => SetProperty(ref _dailyViewsChart, value); }

    private IReadOnlyList<DonutSegment> _jobDonutSegments = [];
    public IReadOnlyList<DonutSegment> JobDonutSegments { get => _jobDonutSegments; set => SetProperty(ref _jobDonutSegments, value); }

    private string _jobDonutCenterTitle = "0%";
    public string JobDonutCenterTitle { get => _jobDonutCenterTitle; set => SetProperty(ref _jobDonutCenterTitle, value); }

    private string _jobDonutCenterSubtitle = "Published";
    public string JobDonutCenterSubtitle { get => _jobDonutCenterSubtitle; set => SetProperty(ref _jobDonutCenterSubtitle, value); }

    public ObservableCollection<InstagramAccount> TopAccounts { get; } = [];
    public ObservableCollection<AccountHealthAlert> HealthAlerts { get; } = [];
    public bool HasNoHealthAlerts => HealthAlerts.Count == 0;
    public ObservableCollection<PublishCampaign> RecentCampaigns { get; } = [];

    // ==================== ACCOUNTS ====================
    public ObservableCollection<SelectableAccountItem> FilteredAccounts { get; } = [];
    public ObservableCollection<string> GroupOptions { get; } = ["All Groups"];

    private string _accountSearch = string.Empty;
    public string AccountSearch
    {
        get => _accountSearch;
        set { if (SetProperty(ref _accountSearch, value)) ApplyAccountFilter(); }
    }

    private string _accountGroupFilter = "All Groups";
    public string AccountGroupFilter
    {
        get => _accountGroupFilter;
        set { if (SetProperty(ref _accountGroupFilter, value)) ApplyAccountFilter(); }
    }

    private string _accountHealthFilter = "All";
    public string AccountHealthFilter
    {
        get => _accountHealthFilter;
        set { if (SetProperty(ref _accountHealthFilter, value)) ApplyAccountFilter(); }
    }

    public string[] HealthFilterOptions { get; } = ["All", "Healthy", "Attention", "NeedsReauth", "RateLimited"];

    private SelectableAccountItem? _selectedAccountItem;
    public SelectableAccountItem? SelectedAccountItem
    {
        get => _selectedAccountItem;
        set
        {
            if (SetProperty(ref _selectedAccountItem, value))
            {
                OnPropertyChanged(nameof(SelectedAccount));
                OnPropertyChanged(nameof(SelectedAccountSparkline));
                RefreshSelectedAccountPosts();
            }
        }
    }

    public InstagramAccount? SelectedAccount => SelectedAccountItem?.Account;

    public IReadOnlyList<double> SelectedAccountSparkline =>
        SelectedAccount?.MetricsHistory.Select(m => (double)m.Views).ToList() ?? [];

    public ObservableCollection<MediaPostRecord> SelectedAccountPosts { get; } = [];

    public int SelectedAccountCount => _state.Accounts.Count(a => a.IsSelected);

    // ==================== BULK PUBLISHER ====================
    public ObservableCollection<SelectableAccountItem> PublisherAccounts { get; } = [];

    private string _campaignName = string.Empty;
    public string CampaignName { get => _campaignName; set => SetProperty(ref _campaignName, value); }

    private MediaKind _publisherMediaKind = MediaKind.Reels;
    public MediaKind PublisherMediaKind
    {
        get => _publisherMediaKind;
        set { if (SetProperty(ref _publisherMediaKind, value)) ValidatePublisherMedia(); }
    }

    public MediaKind[] MediaKindOptions { get; } = [MediaKind.Reels, MediaKind.Video, MediaKind.Image, MediaKind.Story];

    private bool _useLocalFile = true;
    public bool UseLocalFile
    {
        get => _useLocalFile;
        set
        {
            if (SetProperty(ref _useLocalFile, value))
            {
                OnPropertyChanged(nameof(UsePublicUrl));
                ValidatePublisherMedia();
                RefreshOverlayPreview();
            }
        }
    }
    public bool UsePublicUrl
    {
        get => !_useLocalFile;
        set
        {
            if (value) UseLocalFile = false;
        }
    }

    private string _publisherLocalFile = string.Empty;
    public string PublisherLocalFile
    {
        get => _publisherLocalFile;
        set { if (SetProperty(ref _publisherLocalFile, value)) ValidatePublisherMedia(); }
    }

    private string _publisherPublicUrl = string.Empty;
    public string PublisherPublicUrl
    {
        get => _publisherPublicUrl;
        set { if (SetProperty(ref _publisherPublicUrl, value)) ValidatePublisherMedia(); }
    }

    private MediaValidationResult? _mediaValidation;
    public MediaValidationResult? MediaValidation
    {
        get => _mediaValidation;
        set
        {
            SetProperty(ref _mediaValidation, value);
            OnPropertyChanged(nameof(MediaValidationHeadline));
            OnPropertyChanged(nameof(MediaValidationDetails));
            OnPropertyChanged(nameof(HasDuplicateWarning));
            OnPropertyChanged(nameof(DuplicateWarningText));
        }
    }

    public string MediaValidationHeadline
    {
        get
        {
            if (MediaValidation is null) return "No media selected yet";
            return MediaValidation.IsValid
                ? $"Valid • {MediaValidation.DetectedFormat} • {MediaValidation.FileSizeDisplay}"
                : $"Invalid • {string.Join(" ", MediaValidation.Errors)}";
        }
    }

    public string MediaValidationDetails
    {
        get
        {
            if (MediaValidation is null) return string.Empty;
            var parts = new List<string>();
            if (MediaValidation.DurationSeconds.HasValue) parts.Add($"Duration: {MediaValidation.DurationSeconds:0.0}s");
            if (!string.IsNullOrEmpty(MediaValidation.Resolution)) parts.Add($"Stream: {MediaValidation.Resolution}");
            if (!string.IsNullOrEmpty(MediaValidation.Sha256Hex)) parts.Add($"SHA-256: {MediaValidation.Sha256Hex[..16]}...");
            if (MediaValidation.Warnings.Count > 0) parts.Add("Warnings: " + string.Join(" | ", MediaValidation.Warnings));
            return string.Join("  •  ", parts);
        }
    }

    private string _captionTemplate = "{choice:Fresh reel on|New drop from|Watch this on} {name}! Follow {handle} for more.";
    public string CaptionTemplate
    {
        get => _captionTemplate;
        set { if (SetProperty(ref _captionTemplate, value)) UpdateCaptionPreview(); }
    }

    private string _hashtagsText = "#reels #update";
    public string HashtagsText
    {
        get => _hashtagsText;
        set { if (SetProperty(ref _hashtagsText, value)) UpdateCaptionPreview(); }
    }

    private string _coverUrl = string.Empty;
    public string CoverUrl { get => _coverUrl; set => SetProperty(ref _coverUrl, value); }

    private int _thumbOffsetMs;
    public int ThumbOffsetMs { get => _thumbOffsetMs; set => SetProperty(ref _thumbOffsetMs, value); }

    private bool _shareToFeed = true;
    public bool ShareToFeed { get => _shareToFeed; set => SetProperty(ref _shareToFeed, value); }

    private int _staggerSeconds = 15;
    public int StaggerSeconds { get => _staggerSeconds; set => SetProperty(ref _staggerSeconds, value); }

    private int _maxConcurrency = 2;
    public int MaxConcurrency { get => _maxConcurrency; set => SetProperty(ref _maxConcurrency, value); }

    private int _maxRetries = 3;
    public int MaxRetries { get => _maxRetries; set => SetProperty(ref _maxRetries, value); }

    private bool _respectDailyQuota = true;
    public bool RespectDailyQuota { get => _respectDailyQuota; set => SetProperty(ref _respectDailyQuota, value); }

    private bool _dryRunMode;
    public bool DryRunMode { get => _dryRunMode; set => SetProperty(ref _dryRunMode, value); }

    // ==================== OVERLAY STUDIO (GLOBAL TEMPLATE) ====================
    public OverlayConfig GlobalOverlay { get; } = new()
    {
        Enabled = false,
        LayoutMode = OverlayLayoutMode.FramedBorder,
        HeadingText = "WATCH TILL END",
        ShowAccountBar = true,
        AccountLabelTemplate = "{handle}",
        ShowFollowCta = true,
        FollowCtaText = "Follow {handle}"
    };

    public OverlayLayoutMode[] OverlayLayoutOptions { get; } = [OverlayLayoutMode.FramedBorder, OverlayLayoutMode.FloatOverVideo];
    public OverlayCorner[] OverlayCornerOptions { get; } = [OverlayCorner.TopRight, OverlayCorner.TopLeft, OverlayCorner.BottomRight, OverlayCorner.BottomLeft];

    public bool OverlayEnabled
    {
        get => GlobalOverlay.Enabled;
        set { if (GlobalOverlay.Enabled != value) { GlobalOverlay.Enabled = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    private bool _useAccountOverlayOverrides = true;
    public bool UseAccountOverlayOverrides
    {
        get => _useAccountOverlayOverrides;
        set { if (SetProperty(ref _useAccountOverlayOverrides, value)) RefreshOverlayPreview(); }
    }

    public OverlayLayoutMode OverlayLayoutMode
    {
        get => GlobalOverlay.LayoutMode;
        set { if (GlobalOverlay.LayoutMode != value) { GlobalOverlay.LayoutMode = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public string OverlayHeadingText
    {
        get => GlobalOverlay.HeadingText;
        set { if (GlobalOverlay.HeadingText != value) { GlobalOverlay.HeadingText = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public bool OverlayShowAccountBar
    {
        get => GlobalOverlay.ShowAccountBar;
        set { if (GlobalOverlay.ShowAccountBar != value) { GlobalOverlay.ShowAccountBar = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public string OverlayAccountLabelTemplate
    {
        get => GlobalOverlay.AccountLabelTemplate;
        set { if (GlobalOverlay.AccountLabelTemplate != value) { GlobalOverlay.AccountLabelTemplate = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public bool OverlayShowFollowCta
    {
        get => GlobalOverlay.ShowFollowCta;
        set { if (GlobalOverlay.ShowFollowCta != value) { GlobalOverlay.ShowFollowCta = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public string OverlayFollowCtaText
    {
        get => GlobalOverlay.FollowCtaText;
        set { if (GlobalOverlay.FollowCtaText != value) { GlobalOverlay.FollowCtaText = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public string OverlayCustomImagePath
    {
        get => GlobalOverlay.CustomOverlayImagePath;
        set { if (GlobalOverlay.CustomOverlayImagePath != value) { GlobalOverlay.CustomOverlayImagePath = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public bool OverlayCustomImageFullFrame
    {
        get => GlobalOverlay.CustomImageFullFrame;
        set { if (GlobalOverlay.CustomImageFullFrame != value) { GlobalOverlay.CustomImageFullFrame = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public OverlayCorner OverlayCustomImageCorner
    {
        get => GlobalOverlay.CustomImageCorner;
        set { if (GlobalOverlay.CustomImageCorner != value) { GlobalOverlay.CustomImageCorner = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public double OverlayCustomImageOpacity
    {
        get => GlobalOverlay.CustomImageOpacity;
        set { if (Math.Abs(GlobalOverlay.CustomImageOpacity - value) > 0.001) { GlobalOverlay.CustomImageOpacity = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public int OverlayCustomLogoSizePx
    {
        get => GlobalOverlay.CustomLogoSizePx;
        set { if (GlobalOverlay.CustomLogoSizePx != value) { GlobalOverlay.CustomLogoSizePx = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public string OverlayFrameBackgroundHex
    {
        get => GlobalOverlay.FrameBackgroundHex;
        set { if (GlobalOverlay.FrameBackgroundHex != value) { GlobalOverlay.FrameBackgroundHex = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public string OverlayFrameBorderColorHex
    {
        get => GlobalOverlay.FrameBorderColorHex;
        set { if (GlobalOverlay.FrameBorderColorHex != value) { GlobalOverlay.FrameBorderColorHex = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public string OverlayAccentColorHex
    {
        get => GlobalOverlay.AccentColorHex;
        set { if (GlobalOverlay.AccentColorHex != value) { GlobalOverlay.AccentColorHex = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public string OverlayTextColorHex
    {
        get => GlobalOverlay.TextColorHex;
        set { if (GlobalOverlay.TextColorHex != value) { GlobalOverlay.TextColorHex = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public int OverlayFramePaddingPx
    {
        get => GlobalOverlay.FramePaddingPx;
        set { if (GlobalOverlay.FramePaddingPx != value) { GlobalOverlay.FramePaddingPx = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public int OverlayHeadingFontSize
    {
        get => GlobalOverlay.HeadingFontSize;
        set { if (GlobalOverlay.HeadingFontSize != value) { GlobalOverlay.HeadingFontSize = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    public int OverlayCtaFontSize
    {
        get => GlobalOverlay.CtaFontSize;
        set { if (GlobalOverlay.CtaFontSize != value) { GlobalOverlay.CtaFontSize = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }

    private BitmapSource? _overlayPreviewBitmap;
    public BitmapSource? OverlayPreviewBitmap { get => _overlayPreviewBitmap; set => SetProperty(ref _overlayPreviewBitmap, value); }

    private int _previewAccountIndex;
    private string _overlayPreviewLabel = "Account #1";
    public string OverlayPreviewLabel { get => _overlayPreviewLabel; set => SetProperty(ref _overlayPreviewLabel, value); }

    // ==================== POST VARIATIONS (100-500 UNIQUE POSTS) ====================
    public PostVariationConfig VariationConfig { get; } = new();

    public bool VariationsEnabled
    {
        get => VariationConfig.Enabled;
        set { if (VariationConfig.Enabled != value) { VariationConfig.Enabled = value; OnPropertyChanged(); OnPropertyChanged(nameof(VariationStatusBadge)); UpdateCaptionPreview(); } }
    }
    public bool VarRotateThemes
    {
        get => VariationConfig.AutoRotateOverlayThemes;
        set { if (VariationConfig.AutoRotateOverlayThemes != value) { VariationConfig.AutoRotateOverlayThemes = value; OnPropertyChanged(); UpdateCaptionPreview(); } }
    }
    public bool VarRotateLayout
    {
        get => VariationConfig.RotateOverlayLayout;
        set { if (VariationConfig.RotateOverlayLayout != value) { VariationConfig.RotateOverlayLayout = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }
    public bool VarRotateCorner
    {
        get => VariationConfig.RotateLogoCorner;
        set { if (VariationConfig.RotateLogoCorner != value) { VariationConfig.RotateLogoCorner = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }
    public bool VarShuffleHashtags
    {
        get => VariationConfig.AutoShuffleHashtags;
        set { if (VariationConfig.AutoShuffleHashtags != value) { VariationConfig.AutoShuffleHashtags = value; OnPropertyChanged(); UpdateCaptionPreview(); } }
    }
    public bool VarShuffleOrder
    {
        get => VariationConfig.ShuffleAccountOrder;
        set { if (VariationConfig.ShuffleAccountOrder != value) { VariationConfig.ShuffleAccountOrder = value; OnPropertyChanged(); } }
    }
    public bool VarVideoVisuals
    {
        get => VariationConfig.EnableVideoVisualVariants;
        set { if (VariationConfig.EnableVideoVisualVariants != value) { VariationConfig.EnableVideoVisualVariants = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }
    public int VarStaggerMaxSeconds
    {
        get => VariationConfig.StaggerMaxSeconds;
        set { if (VariationConfig.StaggerMaxSeconds != value) { VariationConfig.StaggerMaxSeconds = Math.Clamp(value, 0, 3600); OnPropertyChanged(); } }
    }
    public int VarSeed
    {
        get => VariationConfig.VariantSeed;
        set { if (VariationConfig.VariantSeed != value) { VariationConfig.VariantSeed = value; OnPropertyChanged(); UpdateCaptionPreview(); } }
    }
    public string VarHeadingVariants
    {
        get => VariationConfig.HeadingVariants;
        set { if (VariationConfig.HeadingVariants != value) { VariationConfig.HeadingVariants = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }
    public string VarCtaVariants
    {
        get => VariationConfig.CtaVariants;
        set { if (VariationConfig.CtaVariants != value) { VariationConfig.CtaVariants = value; OnPropertyChanged(); RefreshOverlayPreview(); } }
    }
    public string VarCaptionVariants
    {
        get => VariationConfig.CaptionVariants;
        set { if (VariationConfig.CaptionVariants != value) { VariationConfig.CaptionVariants = value; OnPropertyChanged(); UpdateCaptionPreview(); } }
    }
    public string VarHashtagPools
    {
        get => VariationConfig.HashtagPools;
        set { if (VariationConfig.HashtagPools != value) { VariationConfig.HashtagPools = value; OnPropertyChanged(); UpdateCaptionPreview(); } }
    }
    public string VariationStatusBadge => VariationsEnabled
        ? $"Variations ON • Seed {VarSeed}"
        : "Variations OFF";

    public RelayCommand ApplySmartVariationPresetCommand { get; private set; } = null!;
    public RelayCommand RerollVariationSeedCommand { get; private set; } = null!;
    public RelayCommand PreviewPrevAccountCommand { get; private set; } = null!;
    public RelayCommand PreviewNextAccountCommand { get; private set; } = null!;

    private string _overlayValidationText = string.Empty;
    public string OverlayValidationText { get => _overlayValidationText; set => SetProperty(ref _overlayValidationText, value); }

    public string OverlayStatusBadge => OverlayEnabled
        ? $"Overlay ON • {OverlayLayoutMode}"
        : (UseAccountOverlayOverrides && _state.Accounts.Any(a => a.OverlayOverride?.Enabled == true)
            ? $"Per-Account Only ({_state.Accounts.Count(a => a.OverlayOverride?.Enabled == true)})"
            : "Overlay OFF");

    private string _ffmpegStatusText = "Checking FFmpeg...";
    public string FfmpegStatusText { get => _ffmpegStatusText; set => SetProperty(ref _ffmpegStatusText, value); }

    private bool _isFfmpegAvailable;
    public bool IsFfmpegAvailable { get => _isFfmpegAvailable; set => SetProperty(ref _isFfmpegAvailable, value); }

    private string _publisherSearch = string.Empty;
    public string PublisherSearch
    {
        get => _publisherSearch;
        set { if (SetProperty(ref _publisherSearch, value)) ApplyPublisherFilter(); }
    }

    private string _captionPreviewSummary = "0 / 2,200 chars • 0 hashtags • 0 mentions";
    public string CaptionPreviewSummary { get => _captionPreviewSummary; set => SetProperty(ref _captionPreviewSummary, value); }

    private string _captionPreviewSample = string.Empty;
    public string CaptionPreviewSample { get => _captionPreviewSample; set => SetProperty(ref _captionPreviewSample, value); }

    private string _captionPreviewWarning = string.Empty;
    public string CaptionPreviewWarning { get => _captionPreviewWarning; set => SetProperty(ref _captionPreviewWarning, value); }

    public int PublisherSelectedCount => PublisherAccounts.Count(x => x.IsSelected)
        + _state.Accounts.Count(a => a.IsSelected && PublisherAccounts.All(p => p.Account.Id != a.Id));

    public bool HasDuplicateWarning
    {
        get
        {
            var targets = _state.Accounts.Count(a => a.IsSelected);
            return targets > _state.Settings.DuplicateWarningThreshold && MediaValidation?.IsValid == true;
        }
    }

    public string DuplicateWarningText
    {
        get
        {
            var targets = _state.Accounts.Count(a => a.IsSelected);
            var liveTargets = _state.Accounts.Count(a => a.IsSelected && a.Mode == AccountMode.Live);
            return liveTargets > 0
                ? $"Notice: Publishing identical media to {targets} accounts ({liveTargets} LIVE) can trigger Instagram spam/inauthentic-behavior flags. Use {{choice:...}} caption variations and stagger delays (15–120s+)."
                : $"Notice: Same media queued for {targets} Demo accounts. In Live mode, stagger delays and distinct captions help stay compliant with Meta policies.";
        }
    }

    // ==================== JOB MONITOR ====================
    public ObservableCollection<PublishCampaign> Campaigns { get; } = [];
    public ObservableCollection<PublishJob> FilteredJobs { get; } = [];

    private PublishCampaign? _selectedCampaign;
    public PublishCampaign? SelectedCampaign
    {
        get => _selectedCampaign;
        set
        {
            if (SetProperty(ref _selectedCampaign, value))
            {
                ApplyJobFilter();
                NotifyCampaignCounters();
            }
        }
    }

    private PublishJob? _selectedJob;
    public PublishJob? SelectedJob { get => _selectedJob; set => SetProperty(ref _selectedJob, value); }

    private string _jobStatusFilter = "All";
    public string JobStatusFilter
    {
        get => _jobStatusFilter;
        set { if (SetProperty(ref _jobStatusFilter, value)) ApplyJobFilter(); }
    }

    public string[] JobStatusFilters { get; } = ["All", "Published", "Active", "Pending", "Failed", "Skipped", "Cancelled"];

    public bool CanPauseSelectedCampaign => SelectedCampaign is { Status: CampaignStatus.Running };
    public bool CanResumeSelectedCampaign => SelectedCampaign is { Status: CampaignStatus.Paused or CampaignStatus.Draft } && SelectedCampaign.PendingCount > 0;
    public bool CanRetrySelectedCampaign => SelectedCampaign is { FailedCount: > 0 } && SelectedCampaign.Status != CampaignStatus.Running;

    public int CampaignPublishedCount => SelectedCampaign?.PublishedCount ?? 0;
    public int CampaignActiveCount => SelectedCampaign?.ActiveCount ?? 0;
    public int CampaignPendingCount => SelectedCampaign?.PendingCount ?? 0;
    public int CampaignSkippedCount => SelectedCampaign?.SkippedCount ?? 0;
    public int CampaignFailedCount => SelectedCampaign?.FailedCount ?? 0;

    private void NotifyCampaignCounters()
    {
        OnPropertyChanged(nameof(CanPauseSelectedCampaign));
        OnPropertyChanged(nameof(CanResumeSelectedCampaign));
        OnPropertyChanged(nameof(CanRetrySelectedCampaign));
        OnPropertyChanged(nameof(CampaignPublishedCount));
        OnPropertyChanged(nameof(CampaignActiveCount));
        OnPropertyChanged(nameof(CampaignPendingCount));
        OnPropertyChanged(nameof(CampaignSkippedCount));
        OnPropertyChanged(nameof(CampaignFailedCount));
    }

    // ==================== INTERACTIONS & COMMENTS ====================
    public ObservableCollection<CommentRecord> FilteredComments { get; } = [];
    public ObservableCollection<MediaPostRecord> FilteredMediaPosts { get; } = [];

    private string _commentSearch = string.Empty;
    public string CommentSearch
    {
        get => _commentSearch;
        set { if (SetProperty(ref _commentSearch, value)) ApplyCommentsFilter(); }
    }

    private bool _unrepliedOnly;
    public bool UnrepliedOnly
    {
        get => _unrepliedOnly;
        set { if (SetProperty(ref _unrepliedOnly, value)) ApplyCommentsFilter(); }
    }

    private bool _hiddenOnly;
    public bool HiddenOnly
    {
        get => _hiddenOnly;
        set { if (SetProperty(ref _hiddenOnly, value)) ApplyCommentsFilter(); }
    }

    private string _bulkReplyTemplate = "{choice:Thanks so much|Appreciate you watching|Glad you liked it}, {author}! 🙌";
    public string BulkReplyTemplate { get => _bulkReplyTemplate; set => SetProperty(ref _bulkReplyTemplate, value); }

    private string _mediaSearch = string.Empty;
    public string MediaSearch
    {
        get => _mediaSearch;
        set { if (SetProperty(ref _mediaSearch, value)) ApplyMediaFilter(); }
    }

    // ==================== SETTINGS & DIAGNOSTICS ====================
    public AppSettings Settings => _state.Settings;
    public ObservableCollection<AuditEntry> AuditLogs { get; } = [];

    private string _metaAppSecretInput = string.Empty;
    public string MetaAppSecretInput { get => _metaAppSecretInput; set => SetProperty(ref _metaAppSecretInput, value); }

    public string MetaAppSecretStatus => WindowsDpapiSecretProtector.IsProtected(_state.Settings.EncryptedMetaAppSecret)
        ? "Encrypted secret saved (DPAPI)"
        : "Not configured";

    private string _instagramAppSecretInput = string.Empty;
    public string InstagramAppSecretInput { get => _instagramAppSecretInput; set => SetProperty(ref _instagramAppSecretInput, value); }

    public string InstagramAppSecretStatus => WindowsDpapiSecretProtector.IsProtected(_state.Settings.EncryptedInstagramAppSecret)
        ? "Encrypted secret saved (DPAPI)"
        : "Not configured";

    public string OAuthRedirectUriDisplay => OAuthLoginHelper.GetRedirectUri(_state.Settings.OAuthCallbackPort);

    // ==================== COMMANDS ====================
    public RelayCommand NavigateCommand { get; private set; } = null!;
    public RelayCommand DismissToastCommand { get; private set; } = null!;
    public AsyncRelayCommand SyncSelectedAccountCommand { get; private set; } = null!;
    public AsyncRelayCommand SyncAllSelectedAccountsCommand { get; private set; } = null!;
    public AsyncRelayCommand TestSelectedAccountCommand { get; private set; } = null!;
    public AsyncRelayCommand RefreshSelectedTokenCommand { get; private set; } = null!;
    public RelayCommand RemoveSelectedAccountCommand { get; private set; } = null!;
    public RelayCommand SelectAllFilteredAccountsCommand { get; private set; } = null!;
    public RelayCommand SelectHealthyAccountsCommand { get; private set; } = null!;
    public RelayCommand ClearSelectedAccountsCommand { get; private set; } = null!;
    public RelayCommand SelectPublisherGroupCommand { get; private set; } = null!;
    public RelayCommand InsertTokenCommand { get; private set; } = null!;
    public AsyncRelayCommand LaunchCampaignCommand { get; private set; } = null!;
    public RelayCommand PauseCampaignCommand { get; private set; } = null!;
    public AsyncRelayCommand ResumeCampaignCommand { get; private set; } = null!;
    public AsyncRelayCommand RetryFailedJobsCommand { get; private set; } = null!;
    public RelayCommand CancelCampaignCommand { get; private set; } = null!;
    public RelayCommand DeleteCampaignCommand { get; private set; } = null!;
    public RelayCommand SelectAllCommentsCommand { get; private set; } = null!;
    public RelayCommand ClearCommentsCommand { get; private set; } = null!;
    public AsyncRelayCommand BulkReplyCommentsCommand { get; private set; } = null!;
    public AsyncRelayCommand BulkHideCommentsCommand { get; private set; } = null!;
    public AsyncRelayCommand BulkUnhideCommentsCommand { get; private set; } = null!;
    public AsyncRelayCommand BulkDeleteCommentsCommand { get; private set; } = null!;
    public AsyncRelayCommand SaveSettingsCommand { get; private set; } = null!;
    public RelayCommand ToggleSyncServerCommand { get; private set; } = null!;
    public RelayCommand CopySyncCodeCommand { get; private set; } = null!;
    public RelayCommand RegenerateSyncCodeCommand { get; private set; } = null!;
    public AsyncRelayCommand ApplyBulkEditCommand { get; private set; } = null!;
    public RelayCommand CopyBioDraftCommand { get; private set; } = null!;
    public RelayCommand OpenInstagramProfileCommand { get; private set; } = null!;
    public RelayCommand OpenDataFolderCommand { get; private set; } = null!;
    public RelayCommand ClearAuditLogsCommand { get; private set; } = null!;
    public RelayCommand OpenPermalinkCommand { get; private set; } = null!;
    public RelayCommand OpenLocalFileCommand { get; private set; } = null!;
    public RelayCommand RecheckFfmpegCommand { get; private set; } = null!;
    public RelayCommand CopyFfmpegInstallCommand { get; private set; } = null!;
    public RelayCommand InstallFfmpegCommand { get; private set; } = null!;
    public RelayCommand OpenSetupWizardCommand { get; private set; } = null!;
    public RelayCommand OpenSetupGuideCommand { get; private set; } = null!;
    public RelayCommand CreateBackupCommand { get; private set; } = null!;
    public RelayCommand OpenBackupsFolderCommand { get; private set; } = null!;

    public bool ShouldShowSetupWizardOnStartup =>
        !_state.Settings.HasCompletedSetupWizard &&
        _state.Accounts.Count == 0 &&
        string.IsNullOrWhiteSpace(_state.Settings.MetaAppId) &&
        string.IsNullOrWhiteSpace(_state.Settings.InstagramAppId);

    private void WireCommands()
    {
        NavigateCommand = new RelayCommand(p => { if (p is NavPage np) ActivePage = np; });
        DismissToastCommand = new RelayCommand(() => ToastMessage = string.Empty);

        SyncSelectedAccountCommand = new AsyncRelayCommand(SyncSelectedAccountAsync, onError: e => ShowToast(e.Message, true));
        SyncAllSelectedAccountsCommand = new AsyncRelayCommand(SyncAllSelectedAccountsAsync, onError: e => ShowToast(e.Message, true));
        TestSelectedAccountCommand = new AsyncRelayCommand(TestSelectedAccountAsync, onError: e => ShowToast(e.Message, true));
        RefreshSelectedTokenCommand = new AsyncRelayCommand(RefreshSelectedTokenAsync, onError: e => ShowToast(e.Message, true));
        RemoveSelectedAccountCommand = new RelayCommand(RemoveSelectedAccount);

        SelectAllFilteredAccountsCommand = new RelayCommand(() => SetFilteredSelection(true));
        SelectHealthyAccountsCommand = new RelayCommand(SelectHealthyOnly);
        ClearSelectedAccountsCommand = new RelayCommand(() => SetAllSelection(false));
        SelectPublisherGroupCommand = new RelayCommand(p => SelectByGroup(p as string));
        InsertTokenCommand = new RelayCommand(p => { if (p is string tok) CaptionTemplate = (CaptionTemplate + " " + tok).TrimStart(); });

        LaunchCampaignCommand = new AsyncRelayCommand(LaunchCampaignAsync, onError: e => ShowToast(e.Message, true));
        PauseCampaignCommand = new RelayCommand(PauseSelectedCampaign);
        ResumeCampaignCommand = new AsyncRelayCommand(ResumeSelectedCampaignAsync, onError: e => ShowToast(e.Message, true));
        RetryFailedJobsCommand = new AsyncRelayCommand(RetryFailedJobsAsync, onError: e => ShowToast(e.Message, true));
        CancelCampaignCommand = new RelayCommand(CancelSelectedCampaign);
        DeleteCampaignCommand = new RelayCommand(DeleteSelectedCampaign);

        SelectAllCommentsCommand = new RelayCommand(() => SetCommentSelection(true));
        ClearCommentsCommand = new RelayCommand(() => SetCommentSelection(false));
        BulkReplyCommentsCommand = new AsyncRelayCommand(() => RunBulkCommentActionAsync(CommentBulkActionType.Reply), onError: e => ShowToast(e.Message, true));
        BulkHideCommentsCommand = new AsyncRelayCommand(() => RunBulkCommentActionAsync(CommentBulkActionType.Hide), onError: e => ShowToast(e.Message, true));
        BulkUnhideCommentsCommand = new AsyncRelayCommand(() => RunBulkCommentActionAsync(CommentBulkActionType.Unhide), onError: e => ShowToast(e.Message, true));
        BulkDeleteCommentsCommand = new AsyncRelayCommand(() => RunBulkCommentActionAsync(CommentBulkActionType.Delete), onError: e => ShowToast(e.Message, true));

        SaveSettingsCommand = new AsyncRelayCommand(SaveSettingsAsync, onError: e => ShowToast(e.Message, true));
        ToggleSyncServerCommand = new RelayCommand(ToggleSyncServer);
        CopySyncCodeCommand = new RelayCommand(() =>
        {
            if (string.IsNullOrEmpty(_activeSyncCode)) return;
            Clipboard.SetText(_activeSyncCode);
            ShowToast("Copied Sync Code to clipboard.");
        });
        RegenerateSyncCodeCommand = new RelayCommand(() =>
        {
            _activeSyncCode = SyncCrypto.GenerateSyncCode();
            _state.Settings.EncryptedSyncCode = _protector.Protect(_activeSyncCode);
            OnPropertyChanged(nameof(SyncCodeDisplay));
            _ = QueueSaveAsync();
            ShowToast("Generated new pairing Sync Code.");
        });
        ApplyBulkEditCommand = new AsyncRelayCommand(ApplyBulkEditAsync, onError: e => ShowToast(e.Message, true));
        CopyBioDraftCommand = new RelayCommand(p =>
        {
            if (p is InstagramAccount acc && !string.IsNullOrWhiteSpace(acc.Draft.BioDraft))
            {
                Clipboard.SetText(acc.Draft.BioDraft);
                ShowToast($"Copied bio draft for {acc.Handle}.");
            }
        });
        OpenInstagramProfileCommand = new RelayCommand(p =>
        {
            if (p is string u && !string.IsNullOrWhiteSpace(u))
                OpenPermalink($"https://www.instagram.com/{u.TrimStart('@')}/");
        });
        OpenDataFolderCommand = new RelayCommand(OpenDataFolder);
        ClearAuditLogsCommand = new RelayCommand(() =>
        {
            _state.AuditLogs.Clear();
            AuditLogs.Clear();
            _ = QueueSaveAsync();
            ShowToast("Audit logs cleared.");
        });
        OpenPermalinkCommand = new RelayCommand(OpenPermalink);
        OpenLocalFileCommand = new RelayCommand(OpenLocalFile);
        RecheckFfmpegCommand = new RelayCommand(RefreshFfmpegStatus);
        CopyFfmpegInstallCommand = new RelayCommand(() =>
        {
            Clipboard.SetText("winget install --id Gyan.FFmpeg -e");
            ShowToast("Copied 'winget install --id Gyan.FFmpeg -e' to clipboard.");
        });
        InstallFfmpegCommand = new RelayCommand(InstallFfmpegViaWinget);
        OpenSetupWizardCommand = new RelayCommand(() =>
        {
            var dlg = new Views.SetupWizardDialog(this) { Owner = Application.Current?.MainWindow };
            dlg.ShowDialog();
        });
        OpenSetupGuideCommand = new RelayCommand(OpenSetupGuide);
        CreateBackupCommand = new RelayCommand(() =>
        {
            var p = CreateManualBackup("manual");
            ShowToast(p is null ? "Nothing to back up yet." : $"Backup saved: {Path.GetFileName(p)}", p is null);
        });
        OpenBackupsFolderCommand = new RelayCommand(() =>
        {
            Directory.CreateDirectory(_store.BackupsDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", _store.BackupsDirectory) { UseShellExecute = true });
        });
        ApplySmartVariationPresetCommand = new RelayCommand(() =>
        {
            PostVariationEngine.ApplySmartPreset(VariationConfig);
            if (!GlobalOverlay.Enabled) GlobalOverlay.Enabled = true;
            NotifyVariationProps();
            OnPropertyChanged(nameof(OverlayEnabled));
            UpdateCaptionPreview();
            ShowToast("Loaded Smart Variations preset (8 palettes, headings, CTAs, captions, video tweaks, 15–40s jitter).");
        });
        RerollVariationSeedCommand = new RelayCommand(() =>
        {
            VariationConfig.VariantSeed = Random.Shared.Next(1, 999999);
            OnPropertyChanged(nameof(VarSeed));
            OnPropertyChanged(nameof(VariationStatusBadge));
            UpdateCaptionPreview();
        });
        PreviewPrevAccountCommand = new RelayCommand(() => StepPreviewAccount(-1));
        PreviewNextAccountCommand = new RelayCommand(() => StepPreviewAccount(1));
    }

    private void NotifyVariationProps()
    {
        OnPropertyChanged(nameof(VariationsEnabled));
        OnPropertyChanged(nameof(VarRotateThemes));
        OnPropertyChanged(nameof(VarRotateLayout));
        OnPropertyChanged(nameof(VarRotateCorner));
        OnPropertyChanged(nameof(VarShuffleHashtags));
        OnPropertyChanged(nameof(VarShuffleOrder));
        OnPropertyChanged(nameof(VarVideoVisuals));
        OnPropertyChanged(nameof(VarStaggerMaxSeconds));
        OnPropertyChanged(nameof(VarSeed));
        OnPropertyChanged(nameof(VarHeadingVariants));
        OnPropertyChanged(nameof(VarCtaVariants));
        OnPropertyChanged(nameof(VarCaptionVariants));
        OnPropertyChanged(nameof(VarHashtagPools));
        OnPropertyChanged(nameof(VariationStatusBadge));
    }

    private void StepPreviewAccount(int delta)
    {
        var count = Math.Max(1, _state.Accounts.Count(a => a.IsSelected));
        if (count == 1 && _state.Accounts.Count > 0) count = _state.Accounts.Count;
        _previewAccountIndex = (_previewAccountIndex + delta + count) % count;
        UpdateCaptionPreview();
    }

    // ==================== INITIALIZATION & PERSISTENCE ====================
    public async Task InitializeAsync()
    {
        _state = await _store.LoadAsync();

        // Auto-snapshot existing data whenever upgrading to a newer version so accounts are ALWAYS safe!
        var appVer = CurrentAppVersion;
        var upgraded = false;
        if (!string.IsNullOrWhiteSpace(_state.LastAppVersion) &&
            !string.Equals(_state.LastAppVersion, appVer, StringComparison.OrdinalIgnoreCase) &&
            _state.Accounts.Count > 0)
        {
            _store.CreateSnapshotBackup($"before_v{appVer}");
            AddAudit(AuditLevel.Success, "Upgrade", "", "",
                $"Upgraded cleanly from v{_state.LastAppVersion} → v{appVer}. Preserved {_state.Accounts.Count} connected account(s) with backup snapshot.");
            upgraded = true;
        }
        if (!string.Equals(_state.LastAppVersion, appVer, StringComparison.OrdinalIgnoreCase))
        {
            _state.LastAppVersion = appVer;
            upgraded = true;
        }

        // Auto-heal accidental Graph API version typos (e.g. 'kv27.0' -> 'v27.0')!
        var normalizedVer = OAuthLoginHelper.NormalizeGraphApiVersion(_state.Settings.GraphApiVersion, throwOnInvalid: false);
        if (!string.Equals(_state.Settings.GraphApiVersion?.Trim(), normalizedVer, StringComparison.Ordinal))
        {
            AddAudit(AuditLevel.Warning, "Settings", "", "",
                $"Auto-corrected invalid Graph API Version '{_state.Settings.GraphApiVersion}' → '{normalizedVer}'.");
            _state.Settings.GraphApiVersion = normalizedVer;
            upgraded = true;
        }

        // Any campaign left Running when the app previously exited becomes Paused cleanly so user can resume safely.
        var recovered = 0;
        foreach (var c in _state.Campaigns.Where(c => c.Status == CampaignStatus.Running))
        {
            c.Status = CampaignStatus.Paused;
            foreach (var j in c.Jobs.Where(j => j.IsActive))
            {
                j.Status = JobStatus.Pending;
                j.Timeline.Add(new JobEvent { Timestamp = DateTimeOffset.UtcNow, Status = JobStatus.Pending, Message = "Recovered from previous shutdown; ready to resume from saved checkpoint." });
            }
            recovered++;
        }

        // Purge any leftover Demo records from earlier pre-production versions cleanly.
        var demoIds = _state.Accounts.Where(a => a.Mode == AccountMode.Demo).Select(a => a.Id).ToHashSet();
        var purgedDemo = demoIds.Count > 0;
        if (purgedDemo)
        {
            _state.Accounts.RemoveAll(a => demoIds.Contains(a.Id));
            _state.MediaPosts.RemoveAll(p => demoIds.Contains(p.AccountId));
            _state.Comments.RemoveAll(c => demoIds.Contains(c.AccountId));
            _state.Campaigns.RemoveAll(c => c.Jobs.All(j => j.AccountMode == AccountMode.Demo));
        }

        // Load or generate pairing Sync Code (encrypted via Windows DPAPI).
        if (!string.IsNullOrEmpty(_state.Settings.EncryptedSyncCode))
        {
            try { _activeSyncCode = _protector.Unprotect(_state.Settings.EncryptedSyncCode); } catch { }
        }
        if (string.IsNullOrWhiteSpace(_activeSyncCode))
        {
            _activeSyncCode = SyncCrypto.GenerateSyncCode();
            _state.Settings.EncryptedSyncCode = _protector.Protect(_activeSyncCode);
            await SaveStateAsync();
        }
        else if (purgedDemo || recovered > 0 || upgraded)
        {
            if (recovered > 0)
                AddAudit(AuditLevel.Warning, "Recovery", "", "", $"Recovered {recovered} interrupted campaign(s) cleanly as Paused.");
            await SaveStateAsync();
        }

        OnPropertyChanged(nameof(SyncCodeDisplay));
        OnPropertyChanged(nameof(SyncLanUrlDisplay));
        OnPropertyChanged(nameof(LastSyncDisplay));

        StaggerSeconds = _state.Settings.DefaultStaggerSeconds;
        MaxConcurrency = _state.Settings.DefaultMaxConcurrency;
        MaxRetries = _state.Settings.DefaultMaxRetries;

        RebuildAllCollections();
        UpdateCaptionPreview();
        RefreshFfmpegStatus();
        RefreshOverlayPreview();
        RefreshSystemStats();
        LastSavedDisplay = $"Saved {_state.LastSavedAt.ToLocalTime():HH:mm:ss}";
    }

    public async Task SaveStateAsync()
    {
        await _store.SaveAsync(_state, serializeLock: _stateLock);
        _ = _dispatcher.BeginInvoke(() => LastSavedDisplay = $"Saved {_state.LastSavedAt.ToLocalTime():HH:mm:ss}");
    }

    private async Task QueueSaveAsync()
    {
        lock (_stateLock)
        {
            if (_isDirtySaveQueued) return;
            _isDirtySaveQueued = true;
        }
        await Task.Delay(500).ConfigureAwait(false);
        lock (_stateLock) { _isDirtySaveQueued = false; }
        await SaveStateAsync().ConfigureAwait(false);
    }

    private void RebuildAllCollections()
    {
        RebuildGroups();
        ApplyAccountFilter();
        ApplyPublisherFilter();
        RebuildCampaigns();
        ApplyCommentsFilter();
        ApplyMediaFilter();

        AuditLogs.Clear();
        foreach (var entry in _state.AuditLogs.OrderByDescending(x => x.Timestamp).Take(400))
            AuditLogs.Add(entry);

        RefreshOverviewKpis();
        OnPropertyChanged(nameof(ModeBadgeText));
        OnPropertyChanged(nameof(ConnectedAccountCount));
        OnPropertyChanged(nameof(ConnectedAccountsPreview));
        OnPropertyChanged(nameof(UpgradeSafetyDisplay));
        OnPropertyChanged(nameof(SelectedAccountCount));
        OnPropertyChanged(nameof(PublisherSelectedCount));
        OnPropertyChanged(nameof(MetaAppSecretStatus));
    }

    private void RebuildGroups()
    {
        var current = AccountGroupFilter;
        GroupOptions.Clear();
        GroupOptions.Add("All Groups");
        foreach (var g in _state.Accounts.Select(a => a.Group).Where(g => !string.IsNullOrWhiteSpace(g)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(g => g))
            GroupOptions.Add(g);
        AccountGroupFilter = GroupOptions.Contains(current) ? current : "All Groups";
    }

    private void ApplyAccountFilter()
    {
        var prevId = SelectedAccountItem?.Account.Id;
        var q = AccountSearch.Trim();
        var filtered = _state.Accounts.Where(a =>
        {
            if (AccountGroupFilter != "All Groups" && !string.Equals(a.Group, AccountGroupFilter, StringComparison.OrdinalIgnoreCase))
                return false;
            if (AccountHealthFilter == "Healthy" && a.Health != AccountHealth.Healthy) return false;
            if (AccountHealthFilter == "Attention" && a.Health is AccountHealth.Healthy or AccountHealth.Unknown) return false;
            if (AccountHealthFilter == "NeedsReauth" && a.Health != AccountHealth.NeedsReauth) return false;
            if (AccountHealthFilter == "RateLimited" && a.Health != AccountHealth.RateLimited) return false;
            if (AccountHealthFilter == "Live Only" && a.Mode != AccountMode.Live) return false;
            if (AccountHealthFilter == "Demo Only" && a.Mode != AccountMode.Demo) return false;
            if (!string.IsNullOrEmpty(q) &&
                !a.Username.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !a.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !a.Group.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !a.Tags.Contains(q, StringComparison.OrdinalIgnoreCase))
                return false;
            return true;
        }).OrderBy(a => a.Mode).ThenBy(a => a.Username).ToList();

        FilteredAccounts.Clear();
        foreach (var a in filtered)
        {
            var item = new SelectableAccountItem(a);
            item.SelectionChanged += () =>
            {
                OnPropertyChanged(nameof(SelectedAccountCount));
                OnPropertyChanged(nameof(PublisherSelectedCount));
                OnPropertyChanged(nameof(HasDuplicateWarning));
                OnPropertyChanged(nameof(DuplicateWarningText));
                UpdateCaptionPreview();
            };
            FilteredAccounts.Add(item);
        }

        SelectedAccountItem = FilteredAccounts.FirstOrDefault(x => x.Account.Id == prevId) ?? FilteredAccounts.FirstOrDefault();
    }

    private void ApplyPublisherFilter()
    {
        var q = PublisherSearch.Trim();
        var filtered = _state.Accounts.Where(a =>
            string.IsNullOrEmpty(q) ||
            a.Username.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            a.Group.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            a.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(a => a.Group).ThenBy(a => a.Username).ToList();

        PublisherAccounts.Clear();
        foreach (var a in filtered)
        {
            var item = new SelectableAccountItem(a);
            item.SelectionChanged += () =>
            {
                OnPropertyChanged(nameof(SelectedAccountCount));
                OnPropertyChanged(nameof(PublisherSelectedCount));
                OnPropertyChanged(nameof(HasDuplicateWarning));
                OnPropertyChanged(nameof(DuplicateWarningText));
                UpdateCaptionPreview();
            };
            PublisherAccounts.Add(item);
        }
    }

    private void RebuildCampaigns()
    {
        var prevId = SelectedCampaign?.Id;
        Campaigns.Clear();
        foreach (var c in _state.Campaigns.OrderByDescending(x => x.CreatedAt))
            Campaigns.Add(c);
        SelectedCampaign = Campaigns.FirstOrDefault(c => c.Id == prevId) ?? Campaigns.FirstOrDefault();

        RecentCampaigns.Clear();
        foreach (var c in Campaigns.Take(5))
            RecentCampaigns.Add(c);
    }

    private void ApplyJobFilter()
    {
        FilteredJobs.Clear();
        if (SelectedCampaign is null) return;
        var prevId = SelectedJob?.Id;
        var jobs = SelectedCampaign.Jobs.Where(j => JobStatusFilter switch
        {
            "Published" => j.Status == JobStatus.Published,
            "Active" => j.IsActive,
            "Pending" => j.Status == JobStatus.Pending,
            "Failed" => j.Status == JobStatus.Failed,
            "Skipped" => j.Status == JobStatus.Skipped,
            "Cancelled" => j.Status == JobStatus.Cancelled,
            _ => true
        });
        foreach (var j in jobs)
            FilteredJobs.Add(j);
        SelectedJob = FilteredJobs.FirstOrDefault(x => x.Id == prevId) ?? FilteredJobs.FirstOrDefault();
    }

    private void ApplyCommentsFilter()
    {
        var q = CommentSearch.Trim();
        FilteredComments.Clear();
        var items = _state.Comments
            .Where(c => !c.IsDeleted)
            .Where(c => !UnrepliedOnly || (!c.HasOwnerReply && !c.IsHidden))
            .Where(c => !HiddenOnly || c.IsHidden)
            .Where(c => string.IsNullOrEmpty(q) ||
                        c.Text.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        c.AuthorUsername.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        c.AccountUsername.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(c => c.Timestamp)
            .Take(500);
        foreach (var c in items)
            FilteredComments.Add(c);
    }

    private void ApplyMediaFilter()
    {
        var q = MediaSearch.Trim();
        FilteredMediaPosts.Clear();
        var items = _state.MediaPosts
            .Where(p => string.IsNullOrEmpty(q) ||
                        p.AccountUsername.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        p.Caption.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        p.AccountGroup.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.Timestamp)
            .Take(500);
        foreach (var p in items)
            FilteredMediaPosts.Add(p);
    }

    private void RefreshSelectedAccountPosts()
    {
        SelectedAccountPosts.Clear();
        if (SelectedAccount is null) return;
        foreach (var p in _state.MediaPosts.Where(x => x.AccountId == SelectedAccount.Id).OrderByDescending(x => x.Timestamp).Take(12))
            SelectedAccountPosts.Add(p);
    }

    private void RefreshOverviewKpis()
    {
        var snap = AccountService.ComputeKpis(_state.Accounts, _state.Comments, _state.Campaigns);
        Kpis = snap;

        DailyViewsChart = snap.DailyTrend
            .Select(d => new BarDatum(d.Date.ToString("MM/dd"), d.Views))
            .ToList();

        var totalJobs = snap.PublishedJobs + snap.ActivePublishJobs + snap.PendingJobs + snap.FailedJobs + snap.SkippedJobs;
        var pct = totalJobs > 0 ? Math.Round((double)snap.PublishedJobs / totalJobs * 100.0, 0) : 0;
        JobDonutCenterTitle = $"{pct:0}%";
        JobDonutCenterSubtitle = $"{snap.PublishedJobs}/{totalJobs} pub";
        JobDonutSegments =
        [
            new DonutSegment("Published", snap.PublishedJobs, System.Windows.Media.Color.FromRgb(0x2E, 0xA0, 0x43)),
            new DonutSegment("Active", snap.ActivePublishJobs, System.Windows.Media.Color.FromRgb(0x58, 0xA6, 0xFF)),
            new DonutSegment("Pending", snap.PendingJobs, System.Windows.Media.Color.FromRgb(0x6C, 0x77, 0x87)),
            new DonutSegment("Skipped", snap.SkippedJobs, System.Windows.Media.Color.FromRgb(0xD2, 0x99, 0x22)),
            new DonutSegment("Failed", snap.FailedJobs, System.Windows.Media.Color.FromRgb(0xF8, 0x51, 0x49))
        ];

        TopAccounts.Clear();
        foreach (var a in _state.Accounts.OrderByDescending(x => x.TotalViews).Take(7))
            TopAccounts.Add(a);

        HealthAlerts.Clear();
        foreach (var a in _state.Accounts.Where(x => x.Health is AccountHealth.NeedsReauth or AccountHealth.Error or AccountHealth.TokenExpiring or AccountHealth.RateLimited).Take(8))
        {
            HealthAlerts.Add(new AccountHealthAlert
            {
                Severity = a.Health is AccountHealth.NeedsReauth or AccountHealth.Error ? "Error" : "Warning",
                Title = $"{a.Handle} — {a.Health}",
                Detail = !string.IsNullOrWhiteSpace(a.LastError)
                    ? a.LastError
                    : (a.Health == AccountHealth.TokenExpiring ? $"Token expires in {a.TokenStatusDisplay}" : $"Quota {a.QuotaDisplay}"),
                AccountId = a.Id
            });
        }
        OnPropertyChanged(nameof(HasNoHealthAlerts));
    }

    private void RefreshSystemStats()
    {
        using var proc = Process.GetCurrentProcess();
        var mb = proc.WorkingSet64 / (1024.0 * 1024.0);
        MemoryDisplay = $"RAM: {mb:0.0} MB";
    }

    // ==================== PUBLISHER VALIDATION & EXECUTION ====================
    public void ValidatePublisherMedia()
    {
        if (UseLocalFile)
        {
            MediaValidation = string.IsNullOrWhiteSpace(PublisherLocalFile)
                ? null
                : MediaValidator.ValidateLocalFile(PublisherLocalFile, PublisherMediaKind, computeHash: true);
        }
        else
        {
            MediaValidation = string.IsNullOrWhiteSpace(PublisherPublicUrl)
                ? null
                : MediaValidator.ValidatePublicUrl(PublisherPublicUrl, PublisherMediaKind);
        }
    }

    private InstagramAccount GetPreviewAccount(out int index, out int totalCount)
    {
        var pool = _state.Accounts.Where(a => a.IsSelected).ToList();
        if (pool.Count == 0) pool = _state.Accounts.ToList();
        if (pool.Count == 0)
        {
            index = 0;
            totalCount = 1;
            return new InstagramAccount { Username = "your_account", DisplayName = "Your Account", Group = "Brands" };
        }
        totalCount = pool.Count;
        index = Math.Clamp(_previewAccountIndex % totalCount, 0, totalCount - 1);
        return pool[index];
    }

    private void UpdateCaptionPreview()
    {
        var sampleAccount = GetPreviewAccount(out var idx, out _);
        if (_state.Accounts.Count == 0)
        {
            CaptionPreviewSample = "(Add or select an account to preview expanded caption & variation tokens.)";
            CaptionPreviewSummary = "0 / 2,200 chars";
            CaptionPreviewWarning = string.Empty;
            RefreshOverlayPreview();
            return;
        }
        var rendered = PostVariationEngine.RenderVariedCaption(CaptionTemplate, HashtagsText, VariationConfig, sampleAccount, idx);
        var val = CaptionTemplateEngine.Validate(rendered);
        CaptionPreviewSample = rendered;
        CaptionPreviewSummary = $"{val.CharacterCount} / 2,200 chars • {val.HashtagCount} hashtags • {val.MentionCount} mentions";
        CaptionPreviewWarning = val.Errors.Count > 0
            ? string.Join(" ", val.Errors)
            : (val.Warnings.Count > 0 ? string.Join(" ", val.Warnings) : string.Empty);
        RefreshOverlayPreview();
    }

    private async Task LaunchCampaignAsync()
    {
        ValidatePublisherMedia();
        if (MediaValidation is null || !MediaValidation.IsValid)
        {
            ShowToast(MediaValidation?.Errors.FirstOrDefault() ?? "Select a valid video or image first.", true);
            return;
        }

        var targets = _state.Accounts.Where(a => a.IsSelected).ToList();
        if (targets.Count == 0)
        {
            ShowToast("Select at least one target account on the right.", true);
            return;
        }

        // Validate overlay configuration & custom PNG image paths BEFORE creating a single job!
        if (GlobalOverlay.Enabled)
        {
            var ovVal = OverlayConfigResolver.Validate(GlobalOverlay);
            if (!ovVal.IsValid)
            {
                ShowToast($"Overlay error: {ovVal.Errors[0]}", true);
                return;
            }
        }
        if (UseAccountOverlayOverrides)
        {
            foreach (var acc in targets.Where(a => a.OverlayOverride?.Enabled == true))
            {
                var ovVal = OverlayConfigResolver.Validate(acc.OverlayOverride);
                if (!ovVal.IsValid)
                {
                    ShowToast($"Overlay error on {acc.Handle}: {ovVal.Errors[0]}", true);
                    return;
                }
            }
        }

        // Validate caption across ALL targeted accounts before creating a single job!
        for (var i = 0; i < targets.Count; i++)
        {
            var rendered = PostVariationEngine.RenderVariedCaption(CaptionTemplate, HashtagsText, VariationConfig, targets[i], i);
            var cv = CaptionTemplateEngine.Validate(rendered);
            if (!cv.IsValid)
            {
                ShowToast($"Caption error for {targets[i].Handle}: {cv.Errors[0]}", true);
                return;
            }
        }

        var liveCount = targets.Count(a => a.Mode == AccountMode.Live);
        if (!DryRunMode && liveCount > 0)
        {
            var msg = $"You are about to LIVE-publish this {PublisherMediaKind} to {targets.Count} accounts ({liveCount} LIVE, {targets.Count - liveCount} DEMO).\n\n" +
                      $"Stagger: {StaggerSeconds}s | Concurrency: {MaxConcurrency} | Retries: {MaxRetries}\n\n" +
                      (liveCount > _state.Settings.DuplicateWarningThreshold
                          ? "⚠️ Meta Policy Reminder: Posting identical media to many accounts simultaneously risks spam flags. Ensure every account is authorized and uses distinct captions where appropriate.\n\n"
                          : "") +
                      "Proceed and launch campaign?";
            if (MessageBox.Show(msg, "Confirm Bulk Publish", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
        }

        var campaign = _publishEngine.BuildCampaign(
            CampaignName,
            PublisherMediaKind,
            UseLocalFile ? MediaSourceType.LocalFile : MediaSourceType.PublicUrl,
            PublisherLocalFile,
            PublisherPublicUrl,
            MediaValidation.Sha256Hex,
            MediaValidation.FileSizeBytes,
            CaptionTemplate,
            HashtagsText,
            CoverUrl,
            ThumbOffsetMs,
            ShareToFeed,
            StaggerSeconds,
            MaxConcurrency,
            MaxRetries,
            RespectDailyQuota,
            DryRunMode,
            targets,
            GlobalOverlay,
            UseAccountOverlayOverrides,
            VariationConfig);

        _state.Campaigns.Insert(0, campaign);
        RebuildCampaigns();
        SelectedCampaign = campaign;
        ActivePage = NavPage.JobMonitor;
        await SaveStateAsync();

        ShowToast($"Launched '{campaign.Name}' for {campaign.TotalCount} account(s){(DryRunMode ? " [DRY-RUN]" : "")}.");
        _ = _publishEngine.StartOrResumeAsync(campaign);
    }

    private void PauseSelectedCampaign()
    {
        if (SelectedCampaign is null) return;
        _publishEngine.RequestPause(SelectedCampaign.Id);
        ShowToast($"Pause requested for '{SelectedCampaign.Name}'. Active step will checkpoint cleanly.");
    }

    private async Task ResumeSelectedCampaignAsync()
    {
        if (SelectedCampaign is null) return;
        if (SelectedCampaign.PendingCount == 0)
        {
            ShowToast("No pending jobs left to resume.");
            return;
        }
        ShowToast($"Resuming '{SelectedCampaign.Name}'...");
        _ = _publishEngine.StartOrResumeAsync(SelectedCampaign);
        await Task.CompletedTask;
    }

    private async Task RetryFailedJobsAsync()
    {
        if (SelectedCampaign is null) return;
        var count = _publishEngine.ResetFailedJobsForRetry(SelectedCampaign);
        if (count == 0)
        {
            ShowToast("No failed jobs to retry.");
            return;
        }
        ApplyJobFilter();
        ShowToast($"Queued {count} failed job(s) for retry.");
        _ = _publishEngine.StartOrResumeAsync(SelectedCampaign);
        await Task.CompletedTask;
    }

    private void CancelSelectedCampaign()
    {
        if (SelectedCampaign is null) return;
        if (MessageBox.Show($"Cancel pending jobs in '{SelectedCampaign.Name}'?", "Cancel Campaign", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        _publishEngine.RequestCancel(SelectedCampaign);
        ApplyJobFilter();
        RefreshOverviewKpis();
        ShowToast("Campaign cancelled.");
    }

    private void DeleteSelectedCampaign()
    {
        if (SelectedCampaign is null) return;
        if (_publishEngine.IsRunning(SelectedCampaign.Id))
        {
            ShowToast("Pause or cancel this running campaign before deleting it.", true);
            return;
        }
        if (MessageBox.Show($"Delete campaign record '{SelectedCampaign.Name}' from history? (Published posts on Instagram are NOT deleted.)", "Delete Campaign", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        _state.Campaigns.Remove(SelectedCampaign);
        RebuildCampaigns();
        RefreshOverviewKpis();
        _ = QueueSaveAsync();
        ShowToast("Campaign record deleted.");
    }

    // ==================== ACCOUNTS OPERATIONS ====================
    public async Task AddLiveAccountAsync(InstagramAccount account, string plaintextToken)
    {
        if (_state.Accounts.Any(a => a.IgUserId == account.IgUserId))
            throw new InvalidOperationException($"Account with IG User ID {account.IgUserId} is already connected.");

        account.EncryptedAccessToken = _protector.Protect(plaintextToken);
        account.Mode = AccountMode.Live;
        account.UpdatedAt = DateTimeOffset.UtcNow;
        _state.DeletedAccountIds.RemoveAll(id => string.Equals(id, account.IgUserId, StringComparison.OrdinalIgnoreCase));
        _state.Accounts.Add(account);
        AddAudit(AuditLevel.Success, "Accounts", account.Username, "", $"Added Live account {account.Handle} ({account.AuthProvider}).");
        RebuildAllCollections();
        await SaveStateAsync();
        ShowToast($"Added Live account {account.Handle} (token encrypted with Windows DPAPI).");
    }

    public async Task<string> TestCandidateAccountAsync(InstagramAccount account, string plaintextToken)
    {
        return await _liveGateway.TestConnectionAsync(account, plaintextToken, CancellationToken.None);
    }

    public async Task<List<ResolvedProfileInfo>> ResolveAccountsFromTokenAsync(AuthProvider provider, string plaintextToken)
    {
        return await OAuthLoginHelper.ResolveAccountsFromTokenAsync(
            _http, provider, plaintextToken, _state.Settings.GraphApiVersion, CancellationToken.None);
    }

    public async Task SaveOAuthHintsAsync(string unifiedConfigId, string customRedirectUri)
    {
        _state.Settings.UnifiedLoginConfigId = unifiedConfigId.Trim();
        _state.Settings.CustomOAuthRedirectUri = customRedirectUri.Trim();
        await SaveStateAsync();
    }

    public async Task<int> SignInViaBrowserOAuthAsync(AuthProvider provider, string group, Action<string> onStatus, CancellationToken ct)
    {
        var isIg = provider == AuthProvider.InstagramLoginGraph;
        var appId = (isIg ? _state.Settings.InstagramAppId : _state.Settings.MetaAppId)?.Trim() ?? string.Empty;
        var encSecret = isIg ? _state.Settings.EncryptedInstagramAppSecret : _state.Settings.EncryptedMetaAppSecret;
        if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(encSecret))
        {
            throw new InvalidOperationException(
                isIg
                    ? "Enter your Instagram App ID & App Secret once under Settings & Logs first (from Meta Dashboard → Instagram → API setup with Instagram login)."
                    : "Enter your Meta App ID & App Secret once under Settings & Logs first.");
        }

        var appSecret = _protector.Unprotect(encSecret);
        if (string.IsNullOrWhiteSpace(appSecret))
            throw new InvalidOperationException("Saved App Secret could not be decrypted. Re-enter it in Settings & Logs.");

        var redirectUri = OAuthLoginHelper.GetRedirectUri(_state.Settings.OAuthCallbackPort);
        var state = OAuthLoginHelper.GenerateCsrfState();
        var authUrl = OAuthLoginHelper.BuildAuthorizeUrl(provider, appId, redirectUri, state, _state.Settings.GraphApiVersion, _state.Settings.UnifiedLoginConfigId);

        onStatus("Opening official Instagram/Meta login in your browser — enter username, password & 2FA there...");
        var callbackTask = OAuthLoginHelper.WaitForCallbackCodeAsync(_state.Settings.OAuthCallbackPort, state, TimeSpan.FromMinutes(3), ct);
        Process.Start(new ProcessStartInfo(authUrl) { UseShellExecute = true });

        var code = await callbackTask;
        onStatus("Authorization received! Exchanging for 60-day token & loading account info...");

        var profiles = await OAuthLoginHelper.ExchangeCodeAndResolveAsync(
            _http, provider, appId, appSecret, redirectUri, code, _state.Settings.GraphApiVersion, ct);

        var added = await UpsertResolvedProfilesAsync(profiles, group, "");
        AddAudit(AuditLevel.Success, "OAuth", "", "", $"Connected {added} account(s) via official {provider} browser sign-in.");
        ShowToast($"Connected {added} account(s) cleanly via official login!");
        return added;
    }

    public async Task<int> CompleteManualOAuthCodeAsync(AuthProvider provider, string group, string redirectUri, string codeOrUrl, CancellationToken ct)
    {
        var isIg = provider == AuthProvider.InstagramLoginGraph;
        var appId = (isIg ? _state.Settings.InstagramAppId : _state.Settings.MetaAppId)?.Trim() ?? string.Empty;
        var encSecret = isIg ? _state.Settings.EncryptedInstagramAppSecret : _state.Settings.EncryptedMetaAppSecret;
        if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(encSecret))
            throw new InvalidOperationException("Save your App ID & App Secret under Settings & Logs first.");
        var appSecret = _protector.Unprotect(encSecret);
        if (string.IsNullOrWhiteSpace(appSecret))
            throw new InvalidOperationException("Saved App Secret could not be decrypted. Re-enter it in Settings & Logs.");

        var code = OAuthLoginHelper.ExtractCodeFromInput(codeOrUrl);
        if (string.IsNullOrWhiteSpace(code))
            throw new InvalidOperationException("Could not find an authorization code in that URL.");

        var profiles = await OAuthLoginHelper.ExchangeCodeAndResolveAsync(
            _http, provider, appId, appSecret, redirectUri, code, _state.Settings.GraphApiVersion, ct);
        var added = await UpsertResolvedProfilesAsync(profiles, group, "");
        AddAudit(AuditLevel.Success, "OAuth", "", "", $"Connected {added} account(s) via pasted OAuth redirect URL ({provider}).");
        ShowToast($"Connected {added} account(s) cleanly!");
        return added;
    }

    public async Task<int> UpsertResolvedProfilesAsync(IEnumerable<ResolvedProfileInfo> profiles, string group, string notes)
    {
        var count = 0;
        var cleanGroup = string.IsNullOrWhiteSpace(group) ? "Brands" : group.Trim();
        lock (_stateLock)
        {
            foreach (var p in profiles)
            {
                var existing = _state.Accounts.FirstOrDefault(a => string.Equals(a.IgUserId, p.IgUserId, StringComparison.OrdinalIgnoreCase));
                if (existing is null)
                {
                    _state.DeletedAccountIds.RemoveAll(d => string.Equals(d, p.IgUserId, StringComparison.OrdinalIgnoreCase));
                    _state.Accounts.Add(new InstagramAccount
                    {
                        IgUserId = p.IgUserId,
                        Username = p.Username,
                        DisplayName = p.DisplayName,
                        Group = cleanGroup,
                        Notes = notes ?? string.Empty,
                        Mode = AccountMode.Live,
                        AuthProvider = p.AuthProvider,
                        EncryptedAccessToken = _protector.Protect(p.AccessToken),
                        TokenExpiresAt = p.TokenExpiresAt,
                        FollowersCount = p.FollowersCount,
                        Health = AccountHealth.Healthy,
                        UpdatedAt = DateTimeOffset.UtcNow
                    });
                }
                else
                {
                    existing.Username = string.IsNullOrWhiteSpace(p.Username) ? existing.Username : p.Username;
                    existing.EncryptedAccessToken = _protector.Protect(p.AccessToken);
                    if (p.TokenExpiresAt.HasValue) existing.TokenExpiresAt = p.TokenExpiresAt;
                    existing.FollowersCount = p.FollowersCount;
                    existing.Health = AccountHealth.Healthy;
                    existing.LastError = string.Empty;
                    existing.UpdatedAt = DateTimeOffset.UtcNow;
                }
                count++;
            }
        }
        RebuildAllCollections();
        await SaveStateAsync();
        return count;
    }

    public async Task<string> BulkImportTokensAsync(string rawLines, AuthProvider provider, string defaultGroup, Action<string> onProgress)
    {
        var lines = rawLines
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => l.Length > 10 && !l.StartsWith('#'))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (lines.Count == 0)
            throw new InvalidOperationException("No valid token lines found.");

        using var gate = new SemaphoreSlim(5, 5);
        var resolvedBag = new System.Collections.Concurrent.ConcurrentBag<(ResolvedProfileInfo Info, string Group)>();
        var done = 0;
        var failed = 0;
        var firstError = string.Empty;

        var tasks = lines.Select(async line =>
        {
            await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                var grp = defaultGroup;
                var tok = line;
                var colon = line.IndexOf(':');
                if (colon > 0 && colon < 32 && !line[..colon].Contains("http", StringComparison.OrdinalIgnoreCase))
                {
                    grp = line[..colon].Trim();
                    tok = line[(colon + 1)..].Trim();
                }
                var list = await OAuthLoginHelper.ResolveAccountsFromTokenAsync(_http, provider, tok, _state.Settings.GraphApiVersion, CancellationToken.None).ConfigureAwait(false);
                foreach (var item in list)
                    resolvedBag.Add((item, string.IsNullOrWhiteSpace(grp) ? defaultGroup : grp));
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref failed);
                if (string.IsNullOrEmpty(firstError)) firstError = WindowsDpapiSecretProtector.Redact(ex.Message);
            }
            finally
            {
                var d = Interlocked.Increment(ref done);
                onProgress($"Checking token {d}/{lines.Count} ({resolvedBag.Count} accounts found, {failed} failed)...");
                gate.Release();
            }
        });
        await Task.WhenAll(tasks);

        var addedOrUpdated = 0;
        lock (_stateLock)
        {
            foreach (var (p, grp) in resolvedBag)
            {
                var existing = _state.Accounts.FirstOrDefault(a => string.Equals(a.IgUserId, p.IgUserId, StringComparison.OrdinalIgnoreCase));
                if (existing is null)
                {
                    _state.DeletedAccountIds.RemoveAll(d => string.Equals(d, p.IgUserId, StringComparison.OrdinalIgnoreCase));
                    _state.Accounts.Add(new InstagramAccount
                    {
                        IgUserId = p.IgUserId,
                        Username = p.Username,
                        DisplayName = p.DisplayName,
                        Group = grp,
                        Mode = AccountMode.Live,
                        AuthProvider = p.AuthProvider,
                        EncryptedAccessToken = _protector.Protect(p.AccessToken),
                        FollowersCount = p.FollowersCount,
                        Health = AccountHealth.Healthy,
                        UpdatedAt = DateTimeOffset.UtcNow
                    });
                }
                else
                {
                    existing.EncryptedAccessToken = _protector.Protect(p.AccessToken);
                    existing.FollowersCount = p.FollowersCount;
                    existing.Health = AccountHealth.Healthy;
                    existing.LastError = string.Empty;
                    existing.UpdatedAt = DateTimeOffset.UtcNow;
                }
                addedOrUpdated++;
            }
        }

        if (addedOrUpdated > 0)
        {
            AddAudit(failed == 0 ? AuditLevel.Success : AuditLevel.Warning, "BulkImport", "", "",
                $"Bulk token import: {addedOrUpdated} connected/updated from {lines.Count} line(s), {failed} failed.");
            RebuildAllCollections();
            await SaveStateAsync();
        }
        var summary = $"Connected/updated {addedOrUpdated} account(s) from {lines.Count} token line(s)" +
                      (failed > 0 ? $" • {failed} failed ({firstError})" : "!");
        ShowToast(summary, failed > 0 && addedOrUpdated == 0);
        return summary;
    }

    public CsvImportResult ValidateCsvImport(string content) =>
        CsvAccountService.ParseAndValidate(content, _protector, _state.Accounts.Select(a => a.IgUserId));

    public async Task CommitCsvImportAsync(List<InstagramAccount> accounts)
    {
        foreach (var acc in accounts)
            _state.Accounts.Add(acc);
        AddAudit(AuditLevel.Success, "Accounts", "", "", $"Imported {accounts.Count} Live account(s) via CSV (DPAPI encrypted).");
        RebuildAllCollections();
        await SaveStateAsync();
        ShowToast($"Imported {accounts.Count} account(s). Run 'Sync Selected' to pull live followers & quotas.");
    }

    public string ExportAccountsCsvContent() => CsvAccountService.ExportAccountsCsv(_state.Accounts);
    public string ExportSelectedCampaignCsvContent() => SelectedCampaign is null ? string.Empty : CsvAccountService.ExportCampaignJobsCsv(SelectedCampaign);

    private async Task SyncSelectedAccountAsync()
    {
        if (SelectedAccount is null) return;
        IsBusy = true;
        BusyLabel = $"Syncing {SelectedAccount.Handle}...";
        try
        {
            var (ok, msg, _) = await _accountService.SyncAccountAsync(SelectedAccount, _state.MediaPosts, _state.Comments, CancellationToken.None);
            AddAudit(ok ? AuditLevel.Success : AuditLevel.Error, "Sync", SelectedAccount.Username, "", msg);
            SelectedAccountItem?.NotifyStatsUpdated();
            RefreshSelectedAccountPosts();
            ApplyCommentsFilter();
            ApplyMediaFilter();
            RefreshOverviewKpis();
            OnPropertyChanged(nameof(SelectedAccountSparkline));
            await SaveStateAsync();
            ShowToast(msg, !ok);
        }
        finally { IsBusy = false; BusyLabel = string.Empty; }
    }

    private async Task SyncAllSelectedAccountsAsync()
    {
        var targets = _state.Accounts.Where(a => a.IsSelected).ToList();
        if (targets.Count == 0) targets = FilteredAccounts.Select(x => x.Account).ToList();
        if (targets.Count == 0) { ShowToast("No accounts to sync.", true); return; }

        IsBusy = true;
        var okCount = 0;
        var failCount = 0;
        var doneCount = 0;
        using var gate = new SemaphoreSlim(4, 4);
        try
        {
            var tasks = targets.Select(async acc =>
            {
                await gate.WaitAsync().ConfigureAwait(false);
                try
                {
                    var (ok, _, _) = await _accountService.SyncAccountAsync(acc, _state.MediaPosts, _state.Comments, CancellationToken.None, _stateLock).ConfigureAwait(false);
                    if (ok) Interlocked.Increment(ref okCount); else Interlocked.Increment(ref failCount);
                }
                finally
                {
                    var d = Interlocked.Increment(ref doneCount);
                    _ = _dispatcher.BeginInvoke(() => BusyLabel = $"Syncing {d}/{targets.Count}: {acc.Handle}...");
                    gate.Release();
                }
            });
            await Task.WhenAll(tasks);
            AddAudit(failCount == 0 ? AuditLevel.Success : AuditLevel.Warning, "Sync", "", "", $"Bulk sync finished: {okCount} OK, {failCount} failed.");
            ApplyAccountFilter();
            ApplyCommentsFilter();
            ApplyMediaFilter();
            RefreshOverviewKpis();
            await SaveStateAsync();
            ShowToast($"Synced {okCount} account(s){(failCount > 0 ? $", {failCount} failed" : "")}.", failCount > 0);
        }
        finally { IsBusy = false; BusyLabel = string.Empty; }
    }

    private async Task TestSelectedAccountAsync()
    {
        if (SelectedAccount is null) return;
        IsBusy = true;
        BusyLabel = $"Testing {SelectedAccount.Handle}...";
        try
        {
            var msg = await _accountService.TestAccountAsync(SelectedAccount, CancellationToken.None);
            ShowToast(msg);
        }
        finally { IsBusy = false; BusyLabel = string.Empty; }
    }

    private async Task RefreshSelectedTokenAsync()
    {
        if (SelectedAccount is null) return;
        IsBusy = true;
        BusyLabel = $"Refreshing token for {SelectedAccount.Handle}...";
        try
        {
            var (ok, msg) = await _accountService.RefreshTokenAsync(SelectedAccount, CancellationToken.None);
            AddAudit(ok ? AuditLevel.Success : AuditLevel.Error, "Auth", SelectedAccount.Username, "", msg);
            SelectedAccountItem?.NotifyStatsUpdated();
            RefreshOverviewKpis();
            await SaveStateAsync();
            ShowToast(msg, !ok);
        }
        finally { IsBusy = false; BusyLabel = string.Empty; }
    }

    private void RemoveSelectedAccount()
    {
        if (SelectedAccount is null) return;
        if (MessageBox.Show($"Disconnect {SelectedAccount.Handle} from InstaFleet? This only removes it locally.", "Remove Account", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        var id = SelectedAccount.Id;
        var igUserId = SelectedAccount.IgUserId;
        var handle = SelectedAccount.Handle;
        lock (_stateLock)
        {
            if (!string.IsNullOrWhiteSpace(igUserId) && !_state.DeletedAccountIds.Contains(igUserId, StringComparer.OrdinalIgnoreCase))
                _state.DeletedAccountIds.Add(igUserId);
            _state.Accounts.RemoveAll(a => a.Id == id);
            _state.MediaPosts.RemoveAll(p => p.AccountId == id);
            _state.Comments.RemoveAll(c => c.AccountId == id);
        }
        AddAudit(AuditLevel.Warning, "Accounts", handle, "", $"Removed account {handle}.");
        RebuildAllCollections();
        _ = QueueSaveAsync();
        ShowToast($"Removed {handle}.");
    }

    private void SetFilteredSelection(bool selected)
    {
        foreach (var item in FilteredAccounts) item.IsSelected = selected;
        ApplyPublisherFilter();
        OnPropertyChanged(nameof(SelectedAccountCount));
        OnPropertyChanged(nameof(PublisherSelectedCount));
    }

    private void SetAllSelection(bool selected)
    {
        foreach (var a in _state.Accounts) a.IsSelected = selected;
        foreach (var item in FilteredAccounts) item.IsSelected = selected;
        foreach (var item in PublisherAccounts) item.IsSelected = selected;
        OnPropertyChanged(nameof(SelectedAccountCount));
        OnPropertyChanged(nameof(PublisherSelectedCount));
        UpdateCaptionPreview();
    }

    private void SelectHealthyOnly()
    {
        foreach (var a in _state.Accounts)
            a.IsSelected = a.Health is AccountHealth.Healthy or AccountHealth.Unknown;
        ApplyAccountFilter();
        ApplyPublisherFilter();
        OnPropertyChanged(nameof(SelectedAccountCount));
        OnPropertyChanged(nameof(PublisherSelectedCount));
        UpdateCaptionPreview();
    }

    private void SelectByGroup(string? group)
    {
        if (string.IsNullOrEmpty(group)) return;
        foreach (var a in _state.Accounts)
            a.IsSelected = group == "ALL" || string.Equals(a.Group, group, StringComparison.OrdinalIgnoreCase);
        ApplyAccountFilter();
        ApplyPublisherFilter();
        OnPropertyChanged(nameof(SelectedAccountCount));
        OnPropertyChanged(nameof(PublisherSelectedCount));
        OnPropertyChanged(nameof(HasDuplicateWarning));
        OnPropertyChanged(nameof(DuplicateWarningText));
        UpdateCaptionPreview();
    }

    // ==================== BULK COMMENT MODERATION ====================
    private void SetCommentSelection(bool selected)
    {
        foreach (var c in FilteredComments) c.IsSelected = selected;
        var temp = FilteredComments.ToList();
        FilteredComments.Clear();
        foreach (var c in temp) FilteredComments.Add(c);
    }

    private async Task RunBulkCommentActionAsync(CommentBulkActionType action)
    {
        var selected = FilteredComments.Where(c => c.IsSelected).ToList();
        if (selected.Count == 0)
        {
            ShowToast("Check one or more comments first.", true);
            return;
        }
        if (action == CommentBulkActionType.Delete)
        {
            if (MessageBox.Show($"Permanently delete {selected.Count} selected comment(s)?", "Confirm Bulk Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
        }
        if (action == CommentBulkActionType.Reply && string.IsNullOrWhiteSpace(BulkReplyTemplate))
        {
            ShowToast("Enter a reply template first.", true);
            return;
        }

        IsBusy = true;
        BusyLabel = $"{action} ({selected.Count} comments)...";
        try
        {
            var summary = await _moderationEngine.ExecuteCommentActionAsync(
                selected,
                action,
                BulkReplyTemplate,
                staggerSeconds: 1,
                (done, total, _) => _dispatcher.BeginInvoke(() => BusyLabel = $"{action}: {done}/{total}..."),
                CancellationToken.None);

            foreach (var c in selected) c.IsSelected = false;
            ApplyCommentsFilter();
            RefreshOverviewKpis();
            await SaveStateAsync();
            ShowToast($"Bulk {action}: {summary.Succeeded} succeeded, {summary.Failed} failed.", summary.Failed > 0);
        }
        finally { IsBusy = false; BusyLabel = string.Empty; }
    }

    // ==================== SETTINGS & DEMO CONTROLS ====================
    private async Task SaveSettingsAsync()
    {
        _state.Settings.GraphApiVersion = OAuthLoginHelper.NormalizeGraphApiVersion(_state.Settings.GraphApiVersion, throwOnInvalid: true);
        if (!string.IsNullOrWhiteSpace(MetaAppSecretInput))
        {
            _state.Settings.EncryptedMetaAppSecret = _protector.Protect(MetaAppSecretInput.Trim());
            MetaAppSecretInput = string.Empty;
        }
        if (!string.IsNullOrWhiteSpace(InstagramAppSecretInput))
        {
            _state.Settings.EncryptedInstagramAppSecret = _protector.Protect(InstagramAppSecretInput.Trim());
            InstagramAppSecretInput = string.Empty;
        }
        _state.Settings.DefaultStaggerSeconds = Math.Clamp(_state.Settings.DefaultStaggerSeconds, 0, 3600);
        _state.Settings.DefaultMaxConcurrency = Math.Clamp(_state.Settings.DefaultMaxConcurrency, 1, 10);
        _state.Settings.DefaultMaxRetries = Math.Clamp(_state.Settings.DefaultMaxRetries, 0, 5);
        OnPropertyChanged(nameof(Settings));
        OnPropertyChanged(nameof(MetaAppSecretStatus));
        OnPropertyChanged(nameof(InstagramAppSecretStatus));
        OnPropertyChanged(nameof(OAuthRedirectUriDisplay));
        RefreshFfmpegStatus();
        await SaveStateAsync();
        ShowToast("Settings saved securely (App Secret DPAPI-encrypted).");
    }

    // ==================== BULK EDIT & WINDOWS <-> ANDROID SYNC ====================
    private async Task ApplyBulkEditAsync()
    {
        var targets = _state.Accounts.Where(a => a.IsSelected).ToList();
        if (targets.Count == 0)
        {
            ShowToast("Select one or more accounts first.", true);
            return;
        }
        var now = DateTimeOffset.UtcNow;
        foreach (var acc in targets)
        {
            if (!EditOnlyNonBlank || !string.IsNullOrWhiteSpace(EditBioDraft))
                acc.Draft.BioDraft = EditBioDraft.Length > 150 ? EditBioDraft[..150] : EditBioDraft;
            if (!EditOnlyNonBlank || !string.IsNullOrWhiteSpace(EditTitleDraft))
                acc.Draft.TitleDraft = EditTitleDraft;
            if (!EditOnlyNonBlank || !string.IsNullOrWhiteSpace(EditMentionsDraft))
                acc.Draft.DefaultMentions = EditMentionsDraft;
            if (!EditOnlyNonBlank || !string.IsNullOrWhiteSpace(EditHashtagsDraft))
                acc.Draft.DefaultHashtags = EditHashtagsDraft;
            if (!EditOnlyNonBlank || !string.IsNullOrWhiteSpace(EditPollQuestion))
                acc.Draft.PollQuestionDraft = EditPollQuestion;
            if (!EditOnlyNonBlank || !string.IsNullOrWhiteSpace(EditPollOptionA))
                acc.Draft.PollOptionA = EditPollOptionA;
            if (!EditOnlyNonBlank || !string.IsNullOrWhiteSpace(EditPollOptionB))
                acc.Draft.PollOptionB = EditPollOptionB;
            acc.Draft.UpdatedAt = now;
            acc.UpdatedAt = now;
        }
        CollectionViewSource.GetDefaultView(PublisherAccounts)?.Refresh();
        AddAudit(AuditLevel.Info, "Edit", "", "", $"Bulk-updated draft data across {targets.Count} account(s).");
        await SaveStateAsync();
        ShowToast($"Updated draft data on {targets.Count} account(s). Ready to sync with Android.");
    }

    private void ToggleSyncServer()
    {
        try
        {
            if (_lanSyncServer.IsRunning)
            {
                _lanSyncServer.Stop();
            }
            else
            {
                _lanSyncServer.Start(_state.Settings.SyncPort);
                ShowToast($"Wi-Fi Sync Server active! Enter {SyncLanUrlDisplay} and code {_activeSyncCode} on Android.");
            }
        }
        catch (Exception ex)
        {
            ShowToast($"Could not start Sync Server: {ex.Message}", true);
        }
        OnPropertyChanged(nameof(SyncServerStatusBadge));
        OnPropertyChanged(nameof(SyncServerButtonLabel));
        OnPropertyChanged(nameof(SyncLanUrlDisplay));
    }

    public string ExportEncryptedSyncEnvelope()
    {
        SyncBundle bundle;
        lock (_stateLock)
        {
            bundle = SyncBundleService.BuildBundle(_state, _protector, _state.Settings.SyncIncludeTokens);
        }
        var json = SyncBundleService.SerializeBundle(bundle);
        return SyncCrypto.EncryptJson(json, _activeSyncCode);
    }

    public async Task ImportEncryptedSyncEnvelopeAsync(string encryptedEnvelope)
    {
        var summary = await MergeEncryptedSyncInternalAsync(encryptedEnvelope);
        ShowToast(summary.ToDisplayString());
    }

    private async Task<string> HandleIncomingEncryptedSyncAsync(string incomingEnvelope)
    {
        await MergeEncryptedSyncInternalAsync(incomingEnvelope).ConfigureAwait(false);
        return ExportEncryptedSyncEnvelope();
    }

    private async Task<SyncMergeSummary> MergeEncryptedSyncInternalAsync(string encryptedEnvelope)
    {
        var plainJson = SyncCrypto.DecryptJson(encryptedEnvelope, _activeSyncCode);
        var incoming = SyncBundleService.DeserializeBundle(plainJson);
        SyncMergeSummary summary;
        lock (_stateLock)
        {
            summary = SyncBundleService.MergeBundle(_state, incoming, _protector);
            _state.Settings.LastDeviceSyncAt = DateTimeOffset.UtcNow;
        }
        await SaveStateAsync().ConfigureAwait(false);
        _ = _dispatcher.BeginInvoke(() =>
        {
            RebuildAllCollections();
            OnPropertyChanged(nameof(LastSyncDisplay));
            AddAuditEntryUi(new AuditEntry
            {
                Level = AuditLevel.Success,
                Category = "Sync",
                Message = $"Device sync ({incoming.DeviceName}): {summary.ToDisplayString()}"
            });
        });
        return summary;
    }

    private void OpenDataFolder()
    {
        var dir = Path.GetDirectoryName(_store.FilePath);
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
    }

    private void OpenPermalink(object? parameter)
    {
        if (parameter is string url && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }

    private void OpenLocalFile(object? parameter)
    {
        if (parameter is string path && File.Exists(path))
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    public void RefreshFfmpegStatus()
    {
        var found = VideoOverlayCompositor.FindFfmpegExecutable(_state.Settings.FfmpegPath);
        IsFfmpegAvailable = found is not null;
        FfmpegStatusText = found is not null
            ? $"FFmpeg Ready: {found}"
            : "FFmpeg not found — Image overlays work natively; video overlays need FFmpeg (click 1-Click Install FFmpeg).";
    }

    public void InstallFfmpegViaWinget()
    {
        try
        {
            Process.Start(new ProcessStartInfo("powershell.exe",
                "-NoExit -Command \"Write-Host 'Installing FFmpeg via winget...'; winget install --id Gyan.FFmpeg -e --accept-package-agreements --accept-source-agreements; Write-Host ''; Write-Host 'Done! Return to InstaFleet and click Re-check.' -ForegroundColor Green\"")
            { UseShellExecute = true });
            ShowToast("Opened PowerShell to install FFmpeg. Return and click Re-check when complete.");
        }
        catch (Exception ex)
        {
            ShowToast($"Could not launch installer: {ex.Message}. Run 'winget install --id Gyan.FFmpeg -e' manually.", true);
        }
    }

    public void OpenMetaDevelopersPortal()
    {
        Process.Start(new ProcessStartInfo("https://developers.facebook.com/apps") { UseShellExecute = true });
    }

    public void OpenSetupGuide()
    {
        try
        {
            var baseDir = AppContext.BaseDirectory;
            var localGuide = Path.Combine(baseDir, "SETUP_GUIDE.md");
            if (File.Exists(localGuide))
            {
                Process.Start(new ProcessStartInfo(localGuide) { UseShellExecute = true });
                return;
            }
            var parentGuide = Path.Combine(Directory.GetParent(baseDir.TrimEnd(Path.DirectorySeparatorChar))?.FullName ?? baseDir, "SETUP_GUIDE.md");
            if (File.Exists(parentGuide))
            {
                Process.Start(new ProcessStartInfo(parentGuide) { UseShellExecute = true });
                return;
            }
            Process.Start(new ProcessStartInfo("https://github.com/SagePeeker/InstaFleet#readme") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowToast($"Could not open Setup Guide: {ex.Message}", true);
        }
    }

    public async Task SaveWizardAppCredentialsAsync(
        string igAppId, string igSecret,
        string fbAppId, string fbSecret,
        string? graphApiVersion = null,
        string? unifiedConfigId = null,
        string? customRedirectUri = null)
    {
        if (!string.IsNullOrWhiteSpace(graphApiVersion))
            _state.Settings.GraphApiVersion = OAuthLoginHelper.NormalizeGraphApiVersion(graphApiVersion, throwOnInvalid: true);
        if (unifiedConfigId is not null) _state.Settings.UnifiedLoginConfigId = unifiedConfigId.Trim();
        if (!string.IsNullOrWhiteSpace(customRedirectUri)) _state.Settings.CustomOAuthRedirectUri = customRedirectUri.Trim();
        if (!string.IsNullOrWhiteSpace(igAppId)) _state.Settings.InstagramAppId = igAppId.Trim();
        if (!string.IsNullOrWhiteSpace(igSecret)) _state.Settings.EncryptedInstagramAppSecret = _protector.Protect(igSecret.Trim());
        if (!string.IsNullOrWhiteSpace(fbAppId)) _state.Settings.MetaAppId = fbAppId.Trim();
        if (!string.IsNullOrWhiteSpace(fbSecret)) _state.Settings.EncryptedMetaAppSecret = _protector.Protect(fbSecret.Trim());
        OnPropertyChanged(nameof(Settings));
        OnPropertyChanged(nameof(MetaAppSecretStatus));
        OnPropertyChanged(nameof(InstagramAppSecretStatus));
        await SaveStateAsync();
    }

    public async Task SavePreferredSetupModeAsync(string mode)
    {
        _state.Settings.PreferredSetupMode = mode;
        await SaveStateAsync();
    }

    public string? CreateManualBackup(string reason = "manual") => _store.CreateSnapshotBackup(reason);

    public async Task MarkSetupWizardCompletedAsync(bool completed)
    {
        _state.Settings.HasCompletedSetupWizard = completed;
        await SaveStateAsync();
    }

    public void RefreshOverlayPreview()
    {
        var val = OverlayConfigResolver.Validate(GlobalOverlay);
        var msgs = new List<string>(val.Errors);
        msgs.AddRange(val.Warnings);
        if (GlobalOverlay.Enabled && UsePublicUrl)
            msgs.Add("Overlays require Local File source (Instagram API cannot modify a video served from an external URL).");
        if (GlobalOverlay.Enabled && PublisherMediaKind != MediaKind.Image && !IsFfmpegAvailable)
            msgs.Add("FFmpeg not detected — Dry-Run will still generate PNG previews; install FFmpeg to burn overlays onto live videos.");
        OverlayValidationText = string.Join("  •  ", msgs);
        OnPropertyChanged(nameof(OverlayStatusBadge));

        var previewAccount = GetPreviewAccount(out var pvIndex, out var pvTotal);
        var variantTag = VariationsEnabled ? $" • {PostVariationEngine.BuildVariantSummary(VariationConfig, previewAccount, pvIndex)}" : "";
        OverlayPreviewLabel = $"#{pvIndex + 1}/{pvTotal} {previewAccount.Handle}{variantTag}";
        var effective = OverlayConfigResolver.Resolve(GlobalOverlay, UseAccountOverlayOverrides, previewAccount, pvIndex, variations: VariationConfig);
        if (effective is null)
        {
            var previewStub = GlobalOverlay.Clone();
            previewStub.Enabled = true;
            effective = OverlayConfigResolver.Resolve(previewStub, false, previewAccount, pvIndex, variations: VariationConfig);
        }
        if (effective is not null)
            OverlayPreviewBitmap = WpfOverlayRenderer.RenderPreviewBitmap(effective, 250);
    }

    public async Task ExportOverlayPreviewPngAsync(string outputPath)
    {
        var previewAccount = _state.Accounts.FirstOrDefault(a => a.IsSelected)
                             ?? _state.Accounts.FirstOrDefault()
                             ?? new InstagramAccount { Username = "your_account", DisplayName = "Your Account", Group = "Brands" };
        var cfg = GlobalOverlay.Clone();
        cfg.Enabled = true;
        var resolved = OverlayConfigResolver.Resolve(cfg, UseAccountOverlayOverrides, previewAccount, 0);
        if (resolved is null) return;
        await _overlayRenderer.RenderOverlayPngAsync(resolved, outputPath, CancellationToken.None);
        ShowToast($"Exported 1080×1920 overlay PNG preview to {Path.GetFileName(outputPath)}.");
    }

    public async Task SaveAccountOverlayOverrideAsync(InstagramAccount account, OverlayConfig? overrideConfig)
    {
        account.OverlayOverride = overrideConfig?.Clone();
        account.Draft.UpdatedAt = DateTimeOffset.UtcNow;
        account.UpdatedAt = DateTimeOffset.UtcNow;
        SelectedAccountItem?.NotifyStatsUpdated();
        CollectionViewSource.GetDefaultView(FilteredAccounts)?.Refresh();
        CollectionViewSource.GetDefaultView(PublisherAccounts)?.Refresh();
        OnPropertyChanged(nameof(OverlayStatusBadge));
        RefreshOverlayPreview();
        AddAudit(AuditLevel.Info, "Overlays", account.Username, "",
            overrideConfig is null
                ? $"Reset {account.Handle} overlay to inherit global campaign template."
                : (overrideConfig.Enabled
                    ? $"Saved custom overlay override for {account.Handle} ({overrideConfig.LayoutMode})."
                    : $"Disabled overlays specifically for {account.Handle}."));
        await SaveStateAsync();
        ShowToast(overrideConfig is null
            ? $"{account.Handle} now inherits the global overlay."
            : (overrideConfig.Enabled ? $"Saved custom overlay for {account.Handle}." : $"Overlays disabled for {account.Handle}."));
    }

    // ==================== ENGINE EVENT MARSHALING ====================
    private void OnEngineCampaignUpdated(PublishCampaign campaign)
    {
        _dispatcher.BeginInvoke(() =>
        {
            var idx = Campaigns.IndexOf(campaign);
            if (idx >= 0)
            {
                // Refresh summary bindings smoothly
                NotifyCampaignCounters();
                if (SelectedCampaign?.Id == campaign.Id)
                {
                    var selected = SelectedJob?.Id;
                    ApplyJobFilter();
                    SelectedJob = FilteredJobs.FirstOrDefault(j => j.Id == selected);
                }
            }
            RebuildCampaigns();
            RefreshOverviewKpis();
        });
    }

    private DateTime _lastJobUiRefresh = DateTime.MinValue;
    private void OnEngineJobUpdated(PublishJob job)
    {
        // Throttle bulk UI updates smoothly so 100 concurrent updates never stall the UI thread.
        var now = DateTime.UtcNow;
        if (!job.IsTerminal && (now - _lastJobUiRefresh).TotalMilliseconds < 120) return;
        _lastJobUiRefresh = now;

        _dispatcher.BeginInvoke(() =>
        {
            if (SelectedCampaign?.Id == job.CampaignId)
            {
                if (JobStatusFilter == "All" && FilteredJobs.Count == SelectedCampaign.Jobs.Count)
                {
                    CollectionViewSource.GetDefaultView(FilteredJobs)?.Refresh();
                }
                else
                {
                    var prev = SelectedJob?.Id;
                    ApplyJobFilter();
                    SelectedJob = FilteredJobs.FirstOrDefault(j => j.Id == prev);
                }
                NotifyCampaignCounters();
            }
            CollectionViewSource.GetDefaultView(Campaigns)?.Refresh();
            if (job.IsTerminal)
            {
                RefreshOverviewKpis();
                OnPropertyChanged(nameof(ModeBadgeText));
        OnPropertyChanged(nameof(ConnectedAccountCount));
        OnPropertyChanged(nameof(ConnectedAccountsPreview));
        OnPropertyChanged(nameof(UpgradeSafetyDisplay));
            }
        });
    }

    private void OnAuditLogged(AuditEntry entry)
    {
        _dispatcher.BeginInvoke(() => AddAuditEntryUi(entry));
    }

    private void AddAudit(AuditLevel level, string category, string username, string campaignId, string message)
    {
        AddAuditEntryUi(new AuditEntry
        {
            Level = level,
            Category = category,
            AccountUsername = username,
            CampaignId = campaignId,
            Message = message
        });
    }

    private void AddAuditEntryUi(AuditEntry entry)
    {
        lock (_stateLock)
        {
            _state.AuditLogs.Add(entry);
            if (_state.AuditLogs.Count > 1000)
                _state.AuditLogs.RemoveRange(0, _state.AuditLogs.Count - 1000);
        }

        AuditLogs.Insert(0, entry);
        while (AuditLogs.Count > 400)
            AuditLogs.RemoveAt(AuditLogs.Count - 1);
    }

    public void ShowToast(string message, bool isError = false)
    {
        _dispatcher.BeginInvoke(() =>
        {
            ToastIsError = isError;
            ToastMessage = message;
        });
    }

    public void ReportUnexpectedError(string title, Exception ex)
    {
        var safe = WindowsDpapiSecretProtector.Redact(ex.Message);
        OnAuditLogged(new AuditEntry
        {
            Level = AuditLevel.Error,
            Category = title,
            Message = safe
        });
        ShowToast($"{title}: {safe}", true);
    }

    public void Dispose()
    {
        _lanSyncServer.Dispose();
        _statsTimer.Stop();
        _http.Dispose();
    }
}
