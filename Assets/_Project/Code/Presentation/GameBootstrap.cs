using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TheEmptying.Core;
using TheEmptying.Core.Console;
using TheEmptying.Core.Content;
using TheEmptying.Core.Modules;
using TheEmptying.Core.Rules;
using TheEmptying.Core.Saves;
using TheEmptying.Core.Startup;
using TheEmptying.Core.Timekeeping;
using TheEmptying.Modules.Buildings;
using TheEmptying.Modules.Construction;
using TheEmptying.Modules.Discovery;
using TheEmptying.Modules.Fog;
using TheEmptying.Modules.Jobs;
using TheEmptying.Modules.LooseItems;
using TheEmptying.Modules.Map;
using TheEmptying.Modules.People;
using TheEmptying.Modules.Ponds;
using TheEmptying.Modules.Resources;
using TheEmptying.Modules.Zones;
using TheEmptying.Presentation.Buildings;
using TheEmptying.Presentation.Construction;
using TheEmptying.Presentation.Content;
using TheEmptying.Presentation.DevTools;
using TheEmptying.Presentation.Discovery;
using TheEmptying.Presentation.Jobs;
using TheEmptying.Presentation.Menus;
using TheEmptying.Presentation.People;
using TheEmptying.Presentation.ResourcesWindow;
using TheEmptying.Presentation.Selection;
using TheEmptying.Presentation.Startup;
using TheEmptying.Presentation.World;
using TheEmptying.Presentation.Zones;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using EntityId = TheEmptying.Core.Entities.EntityId;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace TheEmptying.Presentation
{
    /// <summary>
    /// Milestone-1 bootstrap object: builds the Simulation through
    /// SimulationBuilder, drives the clock each frame against real time, and
    /// hosts a minimal HUD and the rule system's question popup. Everything
    /// lives on one component for now; it splits into separate pieces once
    /// there's a gray-box town to justify it.
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour, IPresentationCommands, ILogSink
    {
        private const ulong FixedWorldSeed = 1;
        private const string Speed1GameMinutesPerRealSecondSettingId = "setting.time.speed_1x_game_minutes_per_real_second";
        private const string Speed2GameMinutesPerRealSecondSettingId = "setting.time.speed_2x_game_minutes_per_real_second";
        private const string Speed3GameMinutesPerRealSecondSettingId = "setting.time.speed_3x_game_minutes_per_real_second";
        private const string FrameTimeBudgetMsSettingId = "setting.time.frame_time_budget_ms";

        private Simulation _simulation;
        private double _accumulatedRealSeconds;
        private SimSpeed _speed = SimSpeed.Normal;
        private bool _paused;
        private readonly PerformanceTracker _performanceTracker = new PerformanceTracker();

        /// <summary>
        /// For tests only: multiplies the real time fed into the tick accumulator, so a long
        /// real-time PlayMode test can cover the same in-game days in far less wall-clock time while
        /// still playing the real Game scene at a real game speed. 1 (no change) outside tests.
        /// </summary>
        private double _testTimeMultiplier = 1.0;

        private UIDocument _uiDocument;
        private VisualElement _hudPanel;
        private Label _dateLabel;
        private Label _speedLabel;
        private Label _treasuryLabel;

        private VisualElement _questionPopupRoot;
        private Label _questionPopupCounter;
        private Label _questionPopupTitle;
        private Label _questionPopupBody;
        private VisualElement _questionPopupChoices;
        private readonly List<Action> _questionPopupChoiceActions = new List<Action>();
        private long _questionPopupShownQuestionId = -1;

        /// <summary>
        /// Questions the player has already clicked a choice for, but whose
        /// answer hasn't been applied yet (that happens at the start of the
        /// next real tick). The popup treats these as already resolved; an id
        /// is dropped once it leaves RuleRunner.PendingQuestions.
        /// </summary>
        private readonly HashSet<long> _answeredQuestionIds = new HashSet<long>();

        private string _coreContentFolder;
        private string _modsFolder;
        private string _savesFolder;

        private InputActionAsset _actions;
        private StrategyCameraController _cameraController;

        private readonly FloatingOrigin _floatingOrigin = new FloatingOrigin();
        private MapModule _mapModule;
        private FogModule _fogModule;
        private WorldMapView _worldMapView;
        private MapCursorPresenter _mapCursor;
        private PeopleModule _peopleModule;
        private PersonPresenter _personPresenter;
        private WorldSelectionPresenter _worldSelection;
        private BuildingsModule _buildingsModule;
        private BuildingPresenter _buildingPresenter;
        private ZonesModule _zonesModule;
        private ZonePresenter _zonePresenter;
        private StockpileStackPresenter _stockpileStackPresenter;
        private ZoningMenuPresenter _zoningMenu;
        private OverlaysMenuPresenter _overlaysMenu;
        private bool _zonesOverlayVisible = true;
        private bool _itemIconsOverlayVisible = true;
        private PondsModule _pondsModule;
        private PondsPresenter _pondsPresenter;
        private LooseItemsModule _looseItemsModule;
        private LooseItemPresenter _looseItemPresenter;
        private DiscoveryModule _discoveryModule;
        private DiscoveriesWindowPresenter _discoveriesWindow;
        private ResourcesModule _resourcesModule;
        private ResourcesWindowPresenter _resourcesWindow;
        private PeopleWindowPresenter _peopleWindow;
        private JobsModule _jobsModule;
        private JobsWindowPresenter _jobsWindow;
        private ConstructionModule _constructionModule;
        private ConstructionSitePresenter _constructionSitePresenter;
        private BuildWindowPresenter _buildWindow;
        private BuildPlacementController _buildPlacement;
        private VisualElement _gameOverScreen;
        private Button _zonesButton;
        private Button _discoveriesButton;
        private Button _resourcesButton;
        private Button _overlaysButton;
        private Button _peopleButton;
        private Button _jobsButton;
        private Button _buildButton;

        /// <summary>R11: only set before founding; destroyed for good once the kingdom is founded.</summary>
        private StartingSiteMarkerPresenter _siteMarker;
        private FoundingPopupPresenter _foundingPopup;
        private double _startingSiteWorldX;
        private double _startingSiteWorldZ;

        private readonly CheatMenuRegistry _cheatMenu = new CheatMenuRegistry();
        private DebugWindowPresenter _debugWindow;
        private EscapeMenuPresenter _escapeMenu;
        private SpawnCheat _spawnCheat;
        private VisualElement _errorBadge;
        private Label _errorBadgeErrorsLabel;
        private Label _errorBadgeWarningsLabel;

        /// <summary>R9: the short on-screen message for Quick save/load ("Saved", "Loaded" or an error) - shown for ToastSeconds, then hidden.</summary>
        private const float ToastSeconds = 2.5f;
        private const string QuickSaveName = "quicksave";
        private VisualElement _toastWrapper;
        private Label _toastLabel;
        private float _toastHideAtUnscaledTime = -1f;

        public bool IsPaused => _paused;
        public int Speed => (int)_speed;

        /// <summary>For the PlayMode smoke test: confirms the clock is actually advancing.</summary>
        public long CurrentTick => _simulation.Clock.CurrentTick;

#if UNITY_EDITOR
        /// <summary>
        /// The game's currently-running simulation, for editor tools only (the
        /// rule editor's live trace panel). Never referenced by anything that
        /// ships in a build.
        /// </summary>
        public Simulation SimulationForEditorTools => _simulation;
#endif

        /// <summary>For tests: the simulation's current living entity count.</summary>
        public int EntityCountForTesting => _simulation.Entities.Count;

        /// <summary>For tests: the simulation's current state hash.</summary>
        public ulong StateHashForTesting => _simulation.ComputeStateHash();

        /// <summary>For tests: whether the question popup is currently shown.</summary>
        public bool IsQuestionPopupOpen => _questionPopupRoot.style.display == DisplayStyle.Flex;

        /// <summary>For tests: the currently shown question's title and body.</summary>
        public string QuestionPopupTitle => _questionPopupTitle.text;
        public string QuestionPopupBody => _questionPopupBody.text;

        /// <summary>For tests: how many choice buttons the popup currently shows.</summary>
        public int QuestionPopupChoiceCount => _questionPopupChoices.childCount;

        /// <summary>For tests: runs the same action a real click on one of the popup's choice buttons would.</summary>
        public void ClickQuestionPopupChoiceForTesting(int choiceNumber)
        {
            if (choiceNumber < 1 || choiceNumber > _questionPopupChoiceActions.Count)
            {
                return;
            }

            _questionPopupChoiceActions[choiceNumber - 1]();
        }

        /// <summary>For tests: asks a question not tied to any rule, to exercise the popup without authoring rule content at runtime.</summary>
        public long AskTestQuestionForTesting(string title, string body, string[] choiceTexts, int defaultChoiceNumber)
        {
            return _simulation.RuleRunner.AskQuestion("question.test", title, body, choiceTexts, defaultChoiceNumber);
        }

        private void Awake()
        {
            ResolveFolders();

            StartupReport report;
            try
            {
                report = BuildSimulation();
            }
            catch (ContentValidationException ex)
            {
                ShowContentErrorScreen(ex.Report.Problems);
                return;
            }

            BuildUi();
            WireInput();
            BuildWorld();
            BuildDebugWindow();
            BuildDiscoveriesWindow();
            BuildResourcesWindow();
            BuildPeopleWindow();
            BuildJobsWindow();
            BuildBuildWindow();
            BuildZoningMenu();
            BuildOverlaysMenu();
            RefreshZoneVisibility();
            BuildEscapeMenu();
            BuildFoundingPopup();
            SetupNewGameBeforeFounding();
            BuildCheatMenu();
            _debugWindow.RebuildCheatsStructure();
            LogAndClearAnyStartupFocus();
            Debug.Log($"[TheEmptying] Startup report:\n{report}");
        }

        /// <summary>
        /// R5b: content problems stop the game before anything that would
        /// need a simulation gets built - no world, no camera, no cheat
        /// menu. Logs every problem individually (so the debug window's
        /// Errors tab shows them too, the same as any other startup
        /// error) and shows the full-screen panel in its place. Works
        /// whether the Game scene was reached from the main menu or opened
        /// directly, since both run through this same Awake().
        /// </summary>
        private void ShowContentErrorScreen(IReadOnlyList<ContentValidationProblem> problems)
        {
            foreach (ContentValidationProblem problem in problems)
            {
                Debug.LogError($"[TheEmptying] Content: {problem}");
            }

            var panelSettings = Resources.Load<PanelSettings>("GamePanelSettings");
            if (panelSettings == null)
            {
                Debug.LogError("[TheEmptying] Could not load GamePanelSettings from Resources. The content error screen will not render.");
                return;
            }

            _uiDocument = gameObject.AddComponent<UIDocument>();
            _uiDocument.panelSettings = panelSettings;
            UiPreferences.RegisterPanel(panelSettings);

            VisualElement root = _uiDocument.rootVisualElement;
            root.style.flexGrow = 1;
            root.style.position = Position.Absolute;
            root.style.left = 0;
            root.style.right = 0;
            root.style.top = 0;
            root.style.bottom = 0;

            ContentErrorScreenPresenter.Build(root, problems);
            BuildDebugWindow();

            var asset = Resources.Load<InputActionAsset>("TheEmptyingControls");
            if (asset == null)
            {
                Debug.LogError("[TheEmptying] Could not load TheEmptyingControls input actions from Resources.");
                return;
            }

            _actions = Instantiate(asset);
            InputActionMap gameplayMap = _actions.FindActionMap("Gameplay");
            gameplayMap.FindAction("ToggleDebugWindow").performed += _ => _debugWindow.ToggleWindow();
            _actions.Enable();
        }

        /// <summary>
        /// R2c: logs what (if anything) holds UI focus right after every
        /// panel is built, so a stuck gameplay-key check can never fail
        /// silently again, then clears it - nothing the player has not
        /// clicked into should ever start focused.
        /// </summary>
        private void LogAndClearAnyStartupFocus()
        {
            Focusable focused = _uiDocument?.rootVisualElement?.panel?.focusController?.focusedElement;
            Debug.Log($"[TheEmptying] Input: focused element at startup = {(focused == null ? "(none)" : focused.ToString())}");
            (focused as VisualElement)?.Blur();
        }

        private void OnDestroy()
        {
            _actions?.Disable();
        }

        private void Update()
        {
            ClearUiFocusOnEmptyGameViewClick();
            RefreshQuestionPopup();
            RefreshErrorBadge();
            RefreshCameraInputSuspension();
            RefreshToast();

            if (_paused || IsBlockedByPendingQuestion())
            {
                return;
            }

            double frameRealSeconds = Time.unscaledDeltaTime * _testTimeMultiplier;
            _accumulatedRealSeconds += frameRealSeconds;
            double ticksPerRealSecond = TickRateCalculator.TicksPerRealSecond(CurrentSpeedGameMinutesPerRealSecond());
            int ticksDue = TickRateCalculator.TicksToRun(_accumulatedRealSeconds, ticksPerRealSecond, out double leftoverIfAllRun);

            double frameBudgetMs = _simulation.Settings.Get(FrameTimeBudgetMsSettingId);
            var stopwatch = Stopwatch.StartNew();
            int ticksRun = 0;
            double slowestTickMs = 0;
            while (ticksRun < ticksDue)
            {
                double beforeMs = stopwatch.Elapsed.TotalMilliseconds;
                _simulation.Step();
                ticksRun++;
                double tickMs = stopwatch.Elapsed.TotalMilliseconds - beforeMs;
                if (tickMs > slowestTickMs)
                {
                    slowestTickMs = tickMs;
                }

                if (stopwatch.Elapsed.TotalMilliseconds >= frameBudgetMs)
                {
                    break;
                }
            }

            _accumulatedRealSeconds = TickRateCalculator.ResolveLeftover(leftoverIfAllRun, ticksDue, ticksRun);

            var frameSample = new PerformanceFrameSample(ticksRun, stopwatch.Elapsed.TotalMilliseconds, slowestTickMs);
            _performanceTracker.RecordFrame(frameSample, frameRealSeconds);
            if (_performanceTracker.TryRefresh(ticksPerRealSecond, _simulation.Scheduler, out PerformanceSnapshot snapshot))
            {
                _debugWindow?.UpdatePerformance(snapshot);
            }

            if (ticksRun > 0)
            {
                RefreshHud();
            }
        }

        /// <summary>R29: 1x/2x/3x are each their own "game minutes per real second" setting now, not a shared real-seconds-per-day value scaled by a multiplier.</summary>
        private double CurrentSpeedGameMinutesPerRealSecond()
        {
            return _speed switch
            {
                SimSpeed.Normal => _simulation.Settings.Get(Speed1GameMinutesPerRealSecondSettingId),
                SimSpeed.Fast => _simulation.Settings.Get(Speed2GameMinutesPerRealSecondSettingId),
                SimSpeed.Fastest => _simulation.Settings.Get(Speed3GameMinutesPerRealSecondSettingId),
                _ => 0
            };
        }

        /// <summary>
        /// True while any question is pending AND NOT YET ANSWERED and the
        /// pause setting is on - the clock driver does not advance, and the
        /// player can't unpause, until every pending question has an answer.
        /// Once an answer is queued (AnswerQuestion), the question no longer
        /// counts as blocking even though it isn't applied until the next
        /// real tick runs ProcessQuestionAnswers.
        /// </summary>
        private bool IsBlockedByPendingQuestion()
        {
            if (_simulation.RuleRunner == null || _simulation.Settings.Get(RuleRunner.QuestionsPauseGameSettingId) == 0)
            {
                return false;
            }

            return _simulation.RuleRunner.PendingQuestions.Any(q => !_answeredQuestionIds.Contains(q.QuestionId));
        }

        #region Startup

        private void ResolveFolders()
        {
            _coreContentFolder = Path.Combine(Application.streamingAssetsPath, "Content", "core");
            _modsFolder = Path.Combine(Application.persistentDataPath, "Mods");
            _savesFolder = Path.Combine(Application.persistentDataPath, "Saves");

            Directory.CreateDirectory(_modsFolder);
            Directory.CreateDirectory(_savesFolder);
        }

        private List<string> ResolveSourceFolders()
        {
            var sources = new List<string> { _coreContentFolder };

            if (Directory.Exists(_modsFolder))
            {
                sources.AddRange(Directory.GetDirectories(_modsFolder).OrderBy(d => d, StringComparer.Ordinal));
            }

            return sources;
        }

        private StartupReport BuildSimulation()
        {
            List<string> sources = ResolveSourceFolders();
            var contentAssetProblems = new List<ContentValidationProblem>();
            List<ContentAssetDefinition> contentAssets = LoadContentAssetDefinitions(contentAssetProblems);
            IModule[] modules = ModuleCatalog.CreateModules();

            (Simulation simulation, StartupReport report) = SimulationBuilder.Build(FixedWorldSeed, sources, modules, ErrorMode.Development, logSink: this, contentAssets: contentAssets, contentAssetProblems: contentAssetProblems);
            _simulation = simulation;
            _mapModule = modules.OfType<MapModule>().First();
            _fogModule = modules.OfType<FogModule>().First();
            _buildingsModule = modules.OfType<BuildingsModule>().First();
            _zonesModule = modules.OfType<ZonesModule>().First();
            _pondsModule = modules.OfType<PondsModule>().First();
            _looseItemsModule = modules.OfType<LooseItemsModule>().First();
            _peopleModule = modules.OfType<PeopleModule>().First();
            _discoveryModule = modules.OfType<DiscoveryModule>().First();
            _resourcesModule = modules.OfType<ResourcesModule>().First();
            _jobsModule = modules.OfType<JobsModule>().First();
            _constructionModule = modules.OfType<ConstructionModule>().First();
            WireUpPersonDecisionLog();
            WireUpDiscoveryNotifications();
            WireUpZoneMoveNotifications(null);
            WireUpResourceFoundNotifications(null, null);
            WireUpJobsGameOver(null);

            // The closure reads _simulation live, so it keeps working after a load swaps the field.
            ErrorCatcher.InGameTimestampProvider = () =>
            {
                GameDate date = _simulation.Clock.CurrentDate;
                return $"{date}, {date.ToClockString(false)}";
            };

            BuiltInConsoleCommands.RegisterAll(_simulation, this, this);

            Debug.Log($"[TheEmptying] Startup report:\n{report}");
            return report;
        }

        /// <summary>R13b: sends each logged person decision to the Unity console, and - in the Editor only - forces the log on regardless of the setting's data default, since a build should stay quiet unless the player turns it on.</summary>
        private void WireUpPersonDecisionLog()
        {
            _peopleModule.SetDecisionLogSink(message => Debug.Log($"[People] {message}"));

#if UNITY_EDITOR
            _simulation.Settings.Set(PeopleModule.LogDecisionsSettingId, 1);
#endif
        }

        /// <summary>R14: shows "Discovered: X" the moment something new is recorded, and keeps the Discoveries window's list current if it happens to be open already.</summary>
        private void WireUpDiscoveryNotifications()
        {
            _discoveryModule.Discovered += OnDiscovered;
        }

        private void OnDiscovered(string category, string contentId, long tick)
        {
            ShowToast($"Discovered: {ResolveDiscoveryDisplayName(category, contentId)}");
            _discoveriesWindow?.RefreshIfOpen();
        }

        /// <summary>R24: shows the "finished" and "newly held" Move order popups the moment ZonesModule's periodic check raises them, whether or not that stockpile's info window is open. previousZonesModule (if any) is unsubscribed first, since Load replaces the module instance on every call.</summary>
        private void WireUpZoneMoveNotifications(ZonesModule previousZonesModule)
        {
            if (previousZonesModule != null)
            {
                previousZonesModule.MoveOrderFinished -= OnMoveOrderFinished;
                previousZonesModule.MoveOrderHeld -= OnMoveOrderHeld;
            }

            _zonesModule.MoveOrderFinished += OnMoveOrderFinished;
            _zonesModule.MoveOrderHeld += OnMoveOrderHeld;
        }

        private void OnMoveOrderFinished(EntityId sourceZoneId)
        {
            ShowToast($"Finished moving from {ZoneDisplayNameForToast(sourceZoneId)}.");
        }

        private void OnMoveOrderHeld(EntityId sourceZoneId, string reason)
        {
            ShowToast($"{ZoneDisplayNameForToast(sourceZoneId)}'s move order is on hold: {reason}.");
        }

        private string ZoneDisplayNameForToast(EntityId zoneId)
        {
            if (_zonesModule != null && _zonesModule.TryGetZone(zoneId, out ZoneState zone))
            {
                return string.IsNullOrEmpty(zone.Name) ? "the stockpile" : zone.Name;
            }

            return "the stockpile";
        }

        private string ResolveDiscoveryDisplayName(string category, string contentId)
        {
            if (category == DiscoveryModule.ItemCategory && _simulation.Content.TryGet(BuiltInContentTypes.ItemTypeName, contentId, out ContentEntry itemEntry) && itemEntry.Definition is ItemContent item)
            {
                return item.DisplayName;
            }

            if (category == DiscoveryModule.ResourceCategory && _simulation.Content.TryGet(BuiltInContentTypes.ResourceTypeName, contentId, out ContentEntry resourceEntry) && resourceEntry.Definition is ResourceContent resource)
            {
                return resource.DisplayName;
            }

            if (category == DiscoveryModule.BuildingCategory && _simulation.Content.TryGet(BuiltInContentTypes.BuildingTypeName, contentId, out ContentEntry buildingEntry) && buildingEntry.Definition is BuildingContent building)
            {
                return building.DisplayName;
            }

            if (category == DiscoveryModule.ActionCategory && _simulation.Content.TryGet(BuiltInContentTypes.ActionDefinitionTypeName, contentId, out ContentEntry actionEntry) && actionEntry.Definition is ActionDefinitionContent action)
            {
                return action.DisplayName;
            }

            return contentId;
        }

        /// <summary>Converts every ScriptableObject content asset in the shipped catalog into the plain records the simulation reads.</summary>
        private static List<ContentAssetDefinition> LoadContentAssetDefinitions(List<ContentValidationProblem> problems)
        {
            var catalog = Resources.Load<ContentCatalog>("ContentCatalog");
            if (catalog == null)
            {
                Debug.LogError("[TheEmptying] Could not load ContentCatalog from Resources.");
                return new List<ContentAssetDefinition>();
            }

            return ContentAssetConverter.BuildDefinitions(catalog, problems);
        }

        /// <summary>R6/R7: the full-size chunked world map, its camera, the mouse-cell test helper, and the people presenter. Replaces the R1 TemporaryGround.</summary>
        private void BuildWorld()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                Debug.LogError("[TheEmptying] No main camera found; the strategy camera cannot be attached.");
                return;
            }

            InputActionMap gameplayMap = _actions?.FindActionMap("Gameplay");
            if (gameplayMap == null)
            {
                Debug.LogError("[TheEmptying] No Gameplay action map found; the strategy camera will not respond to input.");
                return;
            }

            _cameraController = camera.gameObject.AddComponent<StrategyCameraController>();
            _cameraController.Initialize(gameplayMap, _simulation.Settings, _uiDocument.rootVisualElement, _mapModule, _floatingOrigin);

            _worldMapView = gameObject.AddComponent<WorldMapView>();
            _worldMapView.Initialize(_mapModule, _pondsModule, _fogModule, _simulation.Settings, _floatingOrigin, _cameraController);

            _mapCursor = gameObject.AddComponent<MapCursorPresenter>();
            _mapCursor.Initialize(_mapModule, _fogModule, _floatingOrigin, camera, _uiDocument.rootVisualElement);

            _personPresenter = gameObject.AddComponent<PersonPresenter>();
            _personPresenter.Initialize(_peopleModule, _mapModule, _floatingOrigin, _worldMapView, _simulation.Settings);

            _pondsPresenter = gameObject.AddComponent<PondsPresenter>();
            _pondsPresenter.Initialize(_pondsModule, _mapModule, _fogModule, _simulation.Settings, _floatingOrigin, _cameraController);

            _buildingPresenter = gameObject.AddComponent<BuildingPresenter>();
            _buildingPresenter.Initialize(_floatingOrigin);

            _constructionSitePresenter = gameObject.AddComponent<ConstructionSitePresenter>();
            _constructionSitePresenter.Initialize(_floatingOrigin, _constructionModule, _fogModule);

            _buildPlacement = gameObject.AddComponent<BuildPlacementController>();
            _buildPlacement.Initialize(_constructionModule, _mapModule, _floatingOrigin, camera, _uiDocument.rootVisualElement, ShowToast);

            _zonePresenter = gameObject.AddComponent<ZonePresenter>();
            _zonePresenter.Initialize(_floatingOrigin, _simulation.Content, _mapModule);
            _zonePresenter.Rebuild(_zonesModule);

            _stockpileStackPresenter = gameObject.AddComponent<StockpileStackPresenter>();
            _stockpileStackPresenter.Initialize(_simulation.Content, _simulation.Settings, _floatingOrigin, camera, _uiDocument.rootVisualElement);
            _stockpileStackPresenter.Rebuild(_zonesModule);
            _stockpileStackPresenter.SetIconsVisible(_itemIconsOverlayVisible);

            _looseItemPresenter = gameObject.AddComponent<LooseItemPresenter>();
            _looseItemPresenter.Initialize(_simulation.Content, _simulation.Settings, _mapModule, _floatingOrigin, camera, _uiDocument.rootVisualElement);
            _looseItemPresenter.Rebuild(_looseItemsModule);
            _looseItemPresenter.SetIconsVisible(_itemIconsOverlayVisible);

            _worldSelection = gameObject.AddComponent<WorldSelectionPresenter>();
            _worldSelection.Initialize(
                _peopleModule,
                _jobsModule,
                _mapModule,
                _buildingsModule,
                _zonesModule,
                _pondsModule,
                _looseItemsModule,
                _constructionModule,
                _fogModule,
                _simulation.Content,
                _floatingOrigin,
                _cameraController,
                _personPresenter,
                _buildingPresenter,
                _zonePresenter,
                _stockpileStackPresenter,
                _constructionSitePresenter,
                _worldMapView.Decorations,
                _pondsPresenter,
                _looseItemPresenter,
                camera,
                _uiDocument.rootVisualElement,
                ShowToast);

            _worldSelection.BuildPlacement = _buildPlacement;
        }

        /// <summary>
        /// The Cheats tab's sections. Rebuilt whenever the simulation is
        /// rebuilt (here, and again after Load) since every control closes
        /// over _simulation - rebuilding keeps the section list itself (not
        /// just each control's live value) in sync with the current content.
        /// </summary>
        private void BuildCheatMenu()
        {
            _cheatMenu.Clear();

            CheatSection time = _cheatMenu.AddSection("Time");
            time.AddToggle("Pause", () => _paused, _ => _simulation.Commands.Execute("pause"));
            time.AddButton("1x", () => _simulation.Commands.Execute("speed 1"));
            time.AddButton("2x", () => _simulation.Commands.Execute("speed 2"));
            time.AddButton("3x", () => _simulation.Commands.Execute("speed 3"));
            time.AddButton("Skip 1 hour", () => _simulation.Commands.Execute("skip 1 h"));
            time.AddButton("Skip 1 day", () => _simulation.Commands.Execute("skip 1 d"));

            CheatSection save = _cheatMenu.AddSection("Save");
            save.AddButton("Quick save", QuickSave);
            save.AddButton("Quick load", QuickLoad);

            foreach (IGrouping<string, SettingDefinition> group in _simulation.Settings.ExportAll().GroupBy(d => d.Category).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                CheatSection section = _cheatMenu.AddSection($"Settings: {group.Key}");
                foreach (SettingDefinition definition in group.OrderBy(d => d.Id, StringComparer.Ordinal))
                {
                    string id = definition.Id;
                    double defaultValue = definition.Default;
                    string tooltip = $"{id}\n{definition.Description}";

                    if (definition.ValueType == SettingValueType.Boolean)
                    {
                        section.AddToggle(
                            definition.Label,
                            () => _simulation.Settings.Get(id) != 0,
                            value => _simulation.Commands.Execute($"set {id} {(value ? 1 : 0)}"),
                            onReset: () => _simulation.Commands.Execute($"set {id} {defaultValue}"),
                            id: id,
                            tooltip: tooltip);
                    }
                    else
                    {
                        section.AddNumber(
                            definition.Label,
                            () => _simulation.Settings.Get(id),
                            value => _simulation.Commands.Execute($"set {id} {value}"),
                            definition.Minimum,
                            definition.Maximum,
                            onReset: () => _simulation.Commands.Execute($"set {id} {defaultValue}"),
                            id: id,
                            tooltip: tooltip);
                    }
                }
            }

            if (_spawnCheat == null)
            {
                _spawnCheat = new SpawnCheat(_cameraController, _floatingOrigin);
            }

            _spawnCheat.BuildSections(_cheatMenu);

            // Rebuilt fresh every time (unlike SpawnCheat): it must always hold the current MapModule, which a Load replaces.
            new MapCheat(_mapModule, _fogModule, _cameraController).BuildSections(_cheatMenu);
            new PeopleCheat(_peopleModule, _cameraController, _worldSelection).BuildSections(_cheatMenu);
            new StockpileCheat(_zonesModule, _worldSelection, _simulation.Content, ShowToast).BuildSections(_cheatMenu);
            new DiscoveryCheat(_discoveryModule).BuildSections(_cheatMenu);
            new TreasuryCheat(_peopleModule, _jobsModule).BuildSections(_cheatMenu);
            new ResourceCheat(_pondsModule, _mapModule, _worldMapView, _worldSelection, ShowToast).BuildSections(_cheatMenu);
        }

        private void BuildDebugWindow()
        {
            _debugWindow = gameObject.AddComponent<DebugWindowPresenter>();
            _debugWindow.Initialize(_uiDocument.rootVisualElement, _cheatMenu, _mapModule, _fogModule, _cameraController);
        }

        /// <summary>R14: the Discoveries window - built once; Load() rebinds it to the freshly loaded DiscoveryModule and content.</summary>
        private void BuildDiscoveriesWindow()
        {
            _discoveriesWindow = gameObject.AddComponent<DiscoveriesWindowPresenter>();
            _discoveriesWindow.Initialize(_uiDocument.rootVisualElement, _discoveryModule, _simulation.Content);
        }

        /// <summary>R26: the Resources window - built once; Load() rebinds it to the freshly loaded ResourcesModule, ZonesModule and content.</summary>
        private void BuildResourcesWindow()
        {
            _resourcesWindow = gameObject.AddComponent<ResourcesWindowPresenter>();
            _resourcesWindow.Initialize(_uiDocument.rootVisualElement, _resourcesModule, _zonesModule, _simulation.Content);
        }

        /// <summary>R26b: the People window - built once; Load() rebinds it to the freshly loaded PeopleModule.</summary>
        private void BuildPeopleWindow()
        {
            _peopleWindow = gameObject.AddComponent<PeopleWindowPresenter>();
            _peopleWindow.Initialize(_uiDocument.rootVisualElement, _peopleModule, _jobsModule, _worldSelection);
        }

        private void BuildJobsWindow()
        {
            _jobsWindow = gameObject.AddComponent<JobsWindowPresenter>();
            _jobsWindow.Initialize(_uiDocument.rootVisualElement, _jobsModule, _peopleModule, _simulation.Content);
        }

        /// <summary>R28: the Build window - built once; Load() rebinds it to the freshly loaded ConstructionModule and content. Choosing a building arms the placement ghost.</summary>
        private void BuildBuildWindow()
        {
            _buildWindow = gameObject.AddComponent<BuildWindowPresenter>();
            _buildWindow.Initialize(_uiDocument.rootVisualElement, _constructionModule, _simulation.Content, buildingId => _buildPlacement?.Arm(buildingId));
        }

        /// <summary>R26: refreshes the Resources window the moment anything is newly found, and shows the "X found Y: Z can now be harvested." popup, whether or not that window happens to be open. previousResourcesModule/previousPeopleModule (if any) are unsubscribed first, since Load() replaces both module instances on every call.</summary>
        private void WireUpResourceFoundNotifications(ResourcesModule previousResourcesModule, PeopleModule previousPeopleModule)
        {
            if (previousResourcesModule != null)
            {
                previousResourcesModule.Found -= OnResourceFound;
            }

            if (previousPeopleModule != null)
            {
                previousPeopleModule.ResourceFoundByScouting -= OnResourceFoundByScouting;
            }

            _resourcesModule.Found += OnResourceFound;
            _peopleModule.ResourceFoundByScouting += OnResourceFoundByScouting;
        }

        private void OnResourceFound(string itemId, string finderName, long tick)
        {
            _resourcesWindow?.RefreshIfOpen();
        }

        private void OnResourceFoundByScouting(string finderName, string resourceDisplayName, string[] itemDisplayNames)
        {
            string items = itemDisplayNames.Length > 0 ? string.Join(" and ", itemDisplayNames) : "it";
            ShowToast($"{finderName} found {resourceDisplayName}: {items} can now be foraged (see Jobs).");
        }

        /// <summary>R27: shows the full-screen game-over message the moment crown debt reaches the game-over setting, and pauses the simulation - the game stops until the player chooses Main menu.</summary>
        private void WireUpJobsGameOver(JobsModule previousJobsModule)
        {
            if (previousJobsModule != null)
            {
                previousJobsModule.GameOverDebtReached -= OnGameOverDebtReached;
            }

            _jobsModule.GameOverDebtReached += OnGameOverDebtReached;
        }

        private void OnGameOverDebtReached()
        {
            SetPaused(true);
            _gameOverScreen?.RemoveFromHierarchy();
            _gameOverScreen = GameOverScreenPresenter.Show(_uiDocument.rootVisualElement);
        }

        /// <summary>R18: the zoning menu and its top-down view - built once; Load() rebinds it to the freshly loaded content. Built after the debug window and every other HUD window, since opening it force-closes all of them.</summary>
        private void BuildZoningMenu()
        {
            _zoningMenu = gameObject.AddComponent<ZoningMenuPresenter>();
            _zoningMenu.Initialize(
                _cameraController,
                _mapModule,
                _zonesModule,
                _simulation.Content,
                _simulation.Settings,
                _floatingOrigin,
                Camera.main,
                this,
                _uiDocument.rootVisualElement,
                _hudPanel,
                _worldMapView.Decorations,
                _personPresenter,
                _debugWindow,
                _discoveriesWindow,
                _resourcesWindow,
                _worldSelection,
                _peopleWindow,
                _jobsWindow,
                _buildWindow,
                HideToastNow,
                ShowToast,
                () => _overlaysMenu?.Close(),
                () =>
                {
                    _zonePresenter.Rebuild(_zonesModule);
                    _stockpileStackPresenter.Rebuild(_zonesModule);
                    _stockpileStackPresenter.SetIconsVisible(_itemIconsOverlayVisible);
                },
                RefreshZoneVisibility);

            _worldSelection.ZoningMenu = _zoningMenu;
            _worldSelection.OnModifyZoneRequested = _zoningMenu.OpenForModify;

            ForceZoningPaintLogOnInEditor();
        }

        /// <summary>R18c: forces the zoning paint debug log on in the Editor, regardless of the setting's data default - a build should stay quiet unless the player turns it on. Must run again after Load(), since loading replaces the settings registry.</summary>
        private void ForceZoningPaintLogOnInEditor()
        {
#if UNITY_EDITOR
            _simulation.Settings.Set(ZoningMenuPresenter.LogPaintingSettingId, 1);
#endif
        }

        /// <summary>R18b: the small Overlays button's popup - "Toggle zones" and (R20) "Item icons".</summary>
        private void BuildOverlaysMenu()
        {
            _overlaysMenu = new OverlaysMenuPresenter();
            _overlaysMenu.Initialize(
                _uiDocument.rootVisualElement,
                _hudPanel,
                _zonesOverlayVisible,
                visible =>
                {
                    _zonesOverlayVisible = visible;
                    RefreshZoneVisibility();
                },
                _itemIconsOverlayVisible,
                visible =>
                {
                    _itemIconsOverlayVisible = visible;
                    _stockpileStackPresenter?.SetIconsVisible(visible);
                    _looseItemPresenter?.SetIconsVisible(visible);
                });
        }

        /// <summary>R18b: zones show whenever the overlay toggle says to, and always while the zoning view is open regardless of that toggle.</summary>
        private void RefreshZoneVisibility()
        {
            _zonePresenter?.SetVisible(_zonesOverlayVisible || (_zoningMenu != null && _zoningMenu.IsOpen));
        }

        /// <summary>R4: Resume/Main Menu/Options/Exit Game, with the shared Options panel and the two Yes/No confirmations.</summary>
        private void BuildEscapeMenu()
        {
            _escapeMenu = gameObject.AddComponent<EscapeMenuPresenter>();
            _escapeMenu.Initialize(_uiDocument.rootVisualElement, this, _debugWindow, _worldSelection, _discoveriesWindow, _resourcesWindow, _peopleWindow, _jobsWindow, _buildWindow);
        }

        /// <summary>R11: "Found your kingdom here?" - opened by clicking the starting site marker.</summary>
        private void BuildFoundingPopup()
        {
            _foundingPopup = new FoundingPopupPresenter();
            _foundingPopup.Initialize(_uiDocument.rootVisualElement, HandleFoundingYes);
        }

        /// <summary>R11: a new game always starts before founding - shows the marker at the one starting site, pauses, and centers the camera on it. Not called after a load; Load has its own equivalent (ShowSiteMarkerIfNotFounded).</summary>
        private void SetupNewGameBeforeFounding()
        {
            BuildSiteMarker();
            _paused = true;
            RefreshHud();
        }

        private void BuildSiteMarker()
        {
            List<StartingSiteDefinition> sites = BuiltInContentTypes.StartingSites(_simulation.Content);
            if (sites.Count == 0)
            {
                Debug.LogError("[TheEmptying] No starting site declared.");
                return;
            }

            // R30: the one starting site always lands at section 1's own deep point now - site.FractionX/FractionZ (the old map-center placeholder) are no longer read for position.
            (_startingSiteWorldX, _startingSiteWorldZ) = _mapModule.ComputeSection1StartingPoint();

            _siteMarker = new GameObject().AddComponent<StartingSiteMarkerPresenter>();
            _siteMarker.Initialize(_floatingOrigin, _startingSiteWorldX, _startingSiteWorldZ);

            _worldSelection.SiteMarker = _siteMarker;
            _worldSelection.OnSiteMarkerClicked = () => _foundingPopup.Open();

            _cameraController.SetFocusPoint((float)_startingSiteWorldX, (float)_startingSiteWorldZ);
        }

        /// <summary>Loaded games only: the marker is Presentation-only (never saved), so it's rebuilt fresh after every load whenever the loaded game hasn't been founded yet.</summary>
        private void ShowSiteMarkerIfNotFounded()
        {
            if (_siteMarker != null)
            {
                Destroy(_siteMarker.gameObject);
                _siteMarker = null;
            }

            _worldSelection.SiteMarker = null;
            _worldSelection.OnSiteMarkerClicked = null;

            if (!_buildingsModule.IsFounded)
            {
                BuildSiteMarker();
            }
        }

        /// <summary>
        /// R11: places the keep on the starting site, clears whatever map
        /// placements it covers, spawns the 9 founders inside it, draws
        /// it, removes the marker for good and unpauses.
        /// </summary>
        private void HandleFoundingYes()
        {
            if (!_simulation.Content.TryGet(BuiltInContentTypes.BuildingTypeName, BuildingsModule.KeepContentId, out ContentEntry entry) || !(entry.Definition is BuildingContent keepContent))
            {
                Debug.LogError("[TheEmptying] building.keep content not found; cannot found the kingdom.");
                return;
            }

            EntityId keepId = _buildingsModule.PlaceBuilding(BuildingsModule.KeepContentId, _startingSiteWorldX, _startingSiteWorldZ, keepContent.FootprintWidth, keepContent.FootprintDepth);

            if (_buildingsModule.TryGetBuilding(keepId, out BuildingState keep))
            {
                var maxExclusive = new CellCoord(keep.MinCell.X + keep.FootprintWidth, keep.MinCell.Z + keep.FootprintDepth);
                _mapModule.RemovePlacementsOverlapping(keep.MinCell, maxExclusive);
                _pondsModule.RemovePondsOverlapping(keep.MinCell, maxExclusive);
            }

            _peopleModule.SpawnFoundersInside(keepId);
            _buildingPresenter.Rebuild(_buildingsModule, _fogModule);

            if (_siteMarker != null)
            {
                Destroy(_siteMarker.gameObject);
                _siteMarker = null;
            }

            _worldSelection.SiteMarker = null;
            _worldSelection.OnSiteMarkerClicked = null;

            SetPaused(false);
        }

        #endregion

        #region Input

        private void WireInput()
        {
            var asset = Resources.Load<InputActionAsset>("TheEmptyingControls");
            if (asset == null)
            {
                Debug.LogError("[TheEmptying] Could not load TheEmptyingControls input actions from Resources.");
                return;
            }

            _actions = Instantiate(asset);
            InputActionMap gameplayMap = _actions.FindActionMap("Gameplay");

            gameplayMap.FindAction("TogglePause").performed += _ => HandleTogglePause();
            gameplayMap.FindAction("SetSpeed1").performed += _ => HandleSetSpeed(1);
            gameplayMap.FindAction("SetSpeed2").performed += _ => HandleSetSpeed(2);
            gameplayMap.FindAction("SetSpeed3").performed += _ => HandleSetSpeed(3);
            gameplayMap.FindAction("ToggleDebugWindow").performed += _ => HandleToggleDebugWindow();
            gameplayMap.FindAction("Escape").performed += _ => HandleEscapeKeyPressed();

            // Always enabled: the keyboard rule is that gameplay keys work unless a text
            // field is actively focused for typing, never that the whole map gets disabled
            // (that is exactly what broke every gameplay key in the old debug console).
            _actions.Enable();

            // R2c: so this can never fail silently again.
            Debug.Log($"[TheEmptying] Input: controls loaded={_actions != null}, Gameplay map enabled={gameplayMap?.enabled ?? false}");
        }

        /// <summary>Space, and the matching HUD button, both funnel through here - and, like every cheat action, through the command system.</summary>
        private void HandleTogglePause()
        {
            if (UiInputUtility.IsTextFieldFocused(_uiDocument.rootVisualElement) || (_escapeMenu != null && _escapeMenu.IsOpen) || (_zoningMenu != null && _zoningMenu.IsOpen))
            {
                return;
            }

            _simulation.Commands.Execute("pause");
        }

        /// <summary>1/2/3, and the matching HUD buttons, both funnel through here. The speed command itself also unpauses.</summary>
        private void HandleSetSpeed(int speed)
        {
            if (UiInputUtility.IsTextFieldFocused(_uiDocument.rootVisualElement) || (_escapeMenu != null && _escapeMenu.IsOpen) || (_zoningMenu != null && _zoningMenu.IsOpen))
            {
                return;
            }

            _simulation.Commands.Execute($"speed {speed}");
        }

        /// <summary>
        /// R4/R8: Escape's single entry point, in strict priority order -
        /// stop typing, then close the debug window, then close the info
        /// window, then hand off to the Escape menu for going back one
        /// step or opening/closing itself. Never gated by the text-field
        /// focus check itself (step 1 IS that check, for every panel at
        /// once), so a stuck focus can never trap the player, same
        /// reasoning as F1.
        /// </summary>
        private void HandleEscapeKeyPressed()
        {
            VisualElement root = _uiDocument.rootVisualElement;
            if (UiInputUtility.IsTextFieldFocused(root))
            {
                (root.panel.focusController.focusedElement as VisualElement)?.Blur();
                return;
            }

            if (_buildPlacement != null && _buildPlacement.IsArmed)
            {
                _buildPlacement.Cancel();
                return;
            }

            if (_debugWindow.IsOpen)
            {
                _debugWindow.ToggleWindow();
                return;
            }

            if (_discoveriesWindow != null && _discoveriesWindow.IsOpen)
            {
                _discoveriesWindow.HandleEscapePressed();
                return;
            }

            if (_resourcesWindow != null && _resourcesWindow.IsOpen)
            {
                _resourcesWindow.HandleEscapePressed();
                return;
            }

            if (_peopleWindow != null && _peopleWindow.IsOpen)
            {
                _peopleWindow.HandleEscapePressed();
                return;
            }

            if (_jobsWindow != null && _jobsWindow.IsOpen)
            {
                _jobsWindow.HandleEscapePressed();
                return;
            }

            if (_buildWindow != null && _buildWindow.IsOpen)
            {
                _buildWindow.HandleEscapePressed();
                return;
            }

            if (_foundingPopup != null && _foundingPopup.IsOpen)
            {
                _foundingPopup.HandleEscapePressed();
                return;
            }

            if (_overlaysMenu != null && _overlaysMenu.IsOpen)
            {
                _overlaysMenu.Close();
                return;
            }

            if (_zoningMenu != null && _zoningMenu.IsOpen)
            {
                _zoningMenu.HandleEscapePressed();
                return;
            }

            if (_worldSelection != null && _worldSelection.IsOpen)
            {
                _worldSelection.HandleEscapePressed();
                return;
            }

            _escapeMenu.HandleEscapePressed();
        }

        /// <summary>
        /// R9: the camera is frozen while the debug window or the Escape
        /// menu is open - recomputed every frame (instead of toggled at
        /// each one's own Open/Close) so the two sources can never fight
        /// over the flag.
        /// </summary>
        private void RefreshCameraInputSuspension()
        {
            if (_cameraController == null)
            {
                return;
            }

            bool shouldSuspend = (_debugWindow != null && _debugWindow.IsOpen) || (_escapeMenu != null && _escapeMenu.IsOpen) || (_foundingPopup != null && _foundingPopup.IsOpen);
            _cameraController.InputSuspended = shouldSuspend;
        }

        /// <summary>F1's entry point - does nothing while the Escape menu is open, since it is modal.</summary>
        private void HandleToggleDebugWindow()
        {
            if ((_escapeMenu != null && _escapeMenu.IsOpen) || (_zoningMenu != null && _zoningMenu.IsOpen))
            {
                return;
            }

            _debugWindow.ToggleWindow();
        }

        /// <summary>A left click that lands on nothing in the UI always clears whatever UI control currently has focus.</summary>
        private void ClearUiFocusOnEmptyGameViewClick()
        {
            if (_uiDocument == null || Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame)
            {
                return;
            }

            VisualElement root = _uiDocument.rootVisualElement;
            if (root?.panel == null || UiInputUtility.IsPointerOverUi(root, Mouse.current.position.ReadValue()))
            {
                return;
            }

            root.panel.focusController.focusedElement?.Blur();
        }

        #endregion

        #region UI

        /// <summary>One UIDocument hosts both the HUD and the question popup.</summary>
        private void BuildUi()
        {
            var panelSettings = Resources.Load<PanelSettings>("GamePanelSettings");
            if (panelSettings == null)
            {
                Debug.LogError("[TheEmptying] Could not load GamePanelSettings from Resources. UI will not render.");
                return;
            }

            _uiDocument = gameObject.AddComponent<UIDocument>();
            _uiDocument.panelSettings = panelSettings;
            UiPreferences.RegisterPanel(panelSettings);

            // The root element's own Yoga style defaults to width/height: auto, which
            // shrinks to fit its (non-absolute) children rather than filling the
            // panel. Every percentage size below is resolved against this element,
            // so it must be stretched to the panel's actual size first.
            VisualElement root = _uiDocument.rootVisualElement;
            root.style.flexGrow = 1;
            root.style.position = Position.Absolute;
            root.style.left = 0;
            root.style.right = 0;
            root.style.top = 0;
            root.style.bottom = 0;
            root.style.flexDirection = FlexDirection.Column;

            // R18g: UI Toolkit gives every runtime panel its own internal, unnamed root
            // (panel.visualTree) that root (UIDocument.rootVisualElement, "root" above) sits
            // inside of - a plain full-screen layout wrapper nobody here ever meant to be a
            // pick target. It was found receiving real pointer events everywhere on screen
            // (reported as a nameless "VisualElement", even over open ground) while chasing
            // R18f's bug, since it's a different object than "root" and so never equal to it in
            // the usual "did this hit nothing real" comparison. It has no content of its own, so
            // picking is turned off here, before anything can rely on that comparison again.
            if (root.panel?.visualTree != null)
            {
                root.panel.visualTree.pickingMode = PickingMode.Ignore;
            }

            BuildHud(root);
            BuildQuestionPopup(root);
            BuildToast(root);
            VersionLabelPresenter.Build(root);
        }

        /// <summary>R9: a small, self-hiding message for Quick save/load results, centered near the top of the screen.</summary>
        private void BuildToast(VisualElement root)
        {
            var wrapper = new VisualElement
            {
                style =
                {
                    position = Position.Absolute,
                    top = 56,
                    left = 0,
                    right = 0,
                    flexDirection = FlexDirection.Row,
                    justifyContent = Justify.Center,
                    display = DisplayStyle.None
                }
            };

            _toastLabel = new Label
            {
                style =
                {
                    color = Color.white,
                    backgroundColor = new Color(0f, 0f, 0f, 0.65f),
                    paddingLeft = 16,
                    paddingRight = 16,
                    paddingTop = 6,
                    paddingBottom = 6,
                    borderTopLeftRadius = 4,
                    borderTopRightRadius = 4,
                    borderBottomLeftRadius = 4,
                    borderBottomRightRadius = 4,
                    whiteSpace = WhiteSpace.Normal,
                    maxWidth = 400
                }
            };

            wrapper.Add(_toastLabel);
            root.Add(wrapper);
            _toastWrapper = wrapper;
        }

        /// <summary>Shows a short message, then hides it again after ToastSeconds.</summary>
        private void ShowToast(string message)
        {
            if (_toastWrapper == null)
            {
                return;
            }

            _toastLabel.text = message;
            _toastWrapper.style.display = DisplayStyle.Flex;
            _toastHideAtUnscaledTime = Time.unscaledTime + ToastSeconds;
        }

        /// <summary>R18: hides a currently-shown toast immediately, instead of waiting for its timer - the zoning view hides every toast the moment it opens.</summary>
        private void HideToastNow()
        {
            if (_toastWrapper == null)
            {
                return;
            }

            _toastWrapper.style.display = DisplayStyle.None;
            _toastHideAtUnscaledTime = -1f;
        }

        private void RefreshToast()
        {
            if (_toastWrapper == null || _toastHideAtUnscaledTime < 0f)
            {
                return;
            }

            if (Time.unscaledTime >= _toastHideAtUnscaledTime)
            {
                _toastWrapper.style.display = DisplayStyle.None;
                _toastHideAtUnscaledTime = -1f;
            }
        }

        /// <summary>The Save cheat section's "Quick save" button - one fixed slot, reusing the existing Save path.</summary>
        private void QuickSave()
        {
            string result = Save(QuickSaveName);
            bool failed = result.StartsWith("Save failed", StringComparison.Ordinal);
            ShowToast(failed ? result : "Saved");
            if (failed)
            {
                Debug.LogError($"[TheEmptying] {result}");
            }
        }

        /// <summary>The Save cheat section's "Quick load" button - restores full state through the existing Load path.</summary>
        private void QuickLoad()
        {
            string result = Load(QuickSaveName);
            bool failed = result.StartsWith("No save named", StringComparison.Ordinal) || result.StartsWith("Load failed", StringComparison.Ordinal);
            ShowToast(failed ? result : $"Loaded (v{Application.version})");
            if (failed)
            {
                Debug.LogError($"[TheEmptying] {result}");
            }
        }

        private void BuildQuestionPopup(VisualElement root)
        {
            var asset = Resources.Load<VisualTreeAsset>("QuestionPopup");
            if (asset == null)
            {
                Debug.LogError("[TheEmptying] Could not load QuestionPopup from Resources. The question popup will not render.");
                return;
            }

            asset.CloneTree(root);

            _questionPopupRoot = root.Q<VisualElement>("question-popup-root");
            _questionPopupCounter = root.Q<Label>("question-popup-counter");
            _questionPopupTitle = root.Q<Label>("question-popup-title");
            _questionPopupBody = root.Q<Label>("question-popup-body");
            _questionPopupChoices = root.Q<VisualElement>("question-popup-choices");

            _questionPopupRoot.style.display = DisplayStyle.None;
        }

        /// <summary>
        /// Shows the oldest pending-and-unanswered question, if any; otherwise
        /// hides the popup. Rebuilds the choice buttons only when the question
        /// being shown actually changes. Also drops any answered-question id
        /// that has finally left the pending list (its answer was applied).
        /// </summary>
        private void RefreshQuestionPopup()
        {
            if (_questionPopupRoot == null)
            {
                return;
            }

            IReadOnlyList<QuestionInfo> allPending = _simulation.RuleRunner?.PendingQuestions ?? Array.Empty<QuestionInfo>();
            _answeredQuestionIds.RemoveWhere(id => !allPending.Any(q => q.QuestionId == id));

            List<QuestionInfo> unanswered = allPending.Where(q => !_answeredQuestionIds.Contains(q.QuestionId)).ToList();
            if (unanswered.Count == 0)
            {
                _questionPopupRoot.style.display = DisplayStyle.None;
                _questionPopupShownQuestionId = -1;
                return;
            }

            QuestionInfo question = unanswered[0];
            if (question.QuestionId == _questionPopupShownQuestionId)
            {
                return;
            }

            _questionPopupShownQuestionId = question.QuestionId;

            _questionPopupCounter.text = unanswered.Count > 1 ? $"1 of {unanswered.Count}" : string.Empty;
            _questionPopupTitle.text = question.Title;
            _questionPopupBody.text = question.Body;

            _questionPopupChoices.Clear();
            _questionPopupChoiceActions.Clear();
            foreach ((int choiceNumber, string text) in question.Choices)
            {
                var button = new Button { text = text };
                button.AddToClassList("question-popup-choice-button");
                void OnClick() => OnQuestionPopupChoiceClicked(question.QuestionId, choiceNumber);
                button.clicked += OnClick;
                _questionPopupChoiceActions.Add(OnClick);
                _questionPopupChoices.Add(button);
            }

            _questionPopupRoot.style.display = DisplayStyle.Flex;
        }

        private void OnQuestionPopupChoiceClicked(long questionId, int choiceNumber)
        {
            string rejection = _simulation.AnswerQuestion(questionId, choiceNumber);
            if (rejection != null)
            {
                Debug.LogWarning($"[TheEmptying] {rejection}");
                return;
            }

            // The popup stops showing this question immediately; the answer
            // itself is applied at the start of the next real tick.
            _answeredQuestionIds.Add(questionId);
            _questionPopupShownQuestionId = -1;
        }

        #endregion

        private void BuildHud(VisualElement root)
        {
            _hudPanel = new VisualElement
            {
                style =
                {
                    // The column root stretches children to its full width by
                    // default; opt this one back out so it just hugs its labels.
                    alignSelf = Align.FlexStart,
                    marginTop = 8,
                    marginLeft = 8,
                    flexDirection = FlexDirection.Row,
                    paddingLeft = 8,
                    paddingRight = 8,
                    paddingTop = 4,
                    paddingBottom = 4,
                    backgroundColor = new Color(0f, 0f, 0f, 0.5f)
                }
            };

            _dateLabel = new Label { style = { color = Color.white, marginRight = 16 } };
            _speedLabel = new Label { style = { color = Color.white, marginRight = 16 } };
            _treasuryLabel = new Label { style = { color = new Color(1f, 0.85f, 0.3f), marginRight = 16 } };

            _hudPanel.Add(_dateLabel);
            _hudPanel.Add(_speedLabel);
            _hudPanel.Add(_treasuryLabel);
            _hudPanel.Add(BuildHudButton("Pause", () => HandleTogglePause()));
            _hudPanel.Add(BuildHudButton("1x", () => HandleSetSpeed(1)));
            _hudPanel.Add(BuildHudButton("2x", () => HandleSetSpeed(2)));
            _hudPanel.Add(BuildHudButton("3x", () => HandleSetSpeed(3)));
            _zonesButton = BuildHudButton("Zones", () => _zoningMenu?.Open());
            _hudPanel.Add(_zonesButton);
            _overlaysButton = BuildHudButton("Overlays", () => OpenHudTabWindow(_overlaysMenu != null && _overlaysMenu.IsOpen, () => _overlaysMenu?.Toggle()));
            _hudPanel.Add(_overlaysButton);
            _discoveriesButton = BuildHudButton("Discoveries", () => OpenHudTabWindow(_discoveriesWindow != null && _discoveriesWindow.IsOpen, () => _discoveriesWindow?.Open()));
            _hudPanel.Add(_discoveriesButton);
            _resourcesButton = BuildHudButton("Resources", () => OpenHudTabWindow(_resourcesWindow != null && _resourcesWindow.IsOpen, () => _resourcesWindow?.Open()));
            _hudPanel.Add(_resourcesButton);
            _peopleButton = BuildHudButton("People", () => OpenHudTabWindow(_peopleWindow != null && _peopleWindow.IsOpen, () => _peopleWindow?.Open()));
            _hudPanel.Add(_peopleButton);
            _jobsButton = BuildHudButton("Jobs", () => OpenHudTabWindow(_jobsWindow != null && _jobsWindow.IsOpen, () => _jobsWindow?.Open()));
            _hudPanel.Add(_jobsButton);
            _buildButton = BuildHudButton("Build", () => OpenHudTabWindow(_buildWindow != null && _buildWindow.IsOpen, () => _buildWindow?.Open()));
            _hudPanel.Add(_buildButton);
            _hudPanel.Add(BuildErrorBadge());
            root.Add(_hudPanel);

            RefreshHud();
        }

        /// <summary>Hidden when there are no errors or warnings. Clicking it opens the debug window on the Errors tab; new errors never do that on their own.</summary>
        private VisualElement BuildErrorBadge()
        {
            _errorBadge = new VisualElement { style = { flexDirection = FlexDirection.Row, marginLeft = 8, display = DisplayStyle.None } };
            _errorBadge.RegisterCallback<ClickEvent>(_ => _debugWindow.OpenOnErrorsTab());

            _errorBadgeErrorsLabel = new Label { style = { color = new Color(1f, 0.35f, 0.35f), marginRight = 8, display = DisplayStyle.None } };
            _errorBadgeWarningsLabel = new Label { style = { color = Color.yellow, display = DisplayStyle.None } };

            _errorBadge.Add(_errorBadgeErrorsLabel);
            _errorBadge.Add(_errorBadgeWarningsLabel);
            return _errorBadge;
        }

        private void RefreshErrorBadge()
        {
            if (_errorBadge == null)
            {
                return;
            }

            int errorCount = ErrorCatcher.ErrorCount;
            int warningCount = ErrorCatcher.WarningCount;

            _errorBadge.style.display = errorCount == 0 && warningCount == 0 ? DisplayStyle.None : DisplayStyle.Flex;

            _errorBadgeErrorsLabel.style.display = errorCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _errorBadgeErrorsLabel.text = $"Errors: {errorCount}";

            _errorBadgeWarningsLabel.style.display = warningCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _errorBadgeWarningsLabel.text = $"Warnings: {warningCount}";
        }

        private static Button BuildHudButton(string text, Action onClick)
        {
            var button = new Button(onClick) { text = text, style = { marginRight = 4 } };
            return button;
        }

        /// <summary>R26b: Resources, Discoveries, People and Overlays act like tabs - opening one closes whichever of them is already open; clicking the open one's own button just closes it (wasOpen true, nothing reopens).</summary>
        private void OpenHudTabWindow(bool wasOpen, Action openAction)
        {
            CloseHudTabWindows();
            if (!wasOpen)
            {
                openAction();
            }
        }

        private void CloseHudTabWindows()
        {
            _discoveriesWindow?.Close();
            _resourcesWindow?.Close();
            _peopleWindow?.Close();
            _jobsWindow?.Close();
            _buildWindow?.Close();
            _overlaysMenu?.Close();
        }

        /// <summary>R29: "3x", or "3x (running at 2.4x)" once the frame time budget has been dropping ticks - 2.4 is this speed's own number (3) scaled by how much of its target rate actually ran, over the last ~1 real second.</summary>
        private string FormatSpeedLabel()
        {
            int chosenSpeed = (int)_speed;
            PerformanceSnapshot snapshot = _performanceTracker.LastSnapshot;
            if (snapshot == null || snapshot.TargetTicksPerRealSecond <= 0)
            {
                return $"{chosenSpeed}x";
            }

            double ratio = snapshot.ActualTicksPerRealSecond / snapshot.TargetTicksPerRealSecond;
            if (ratio >= 0.995)
            {
                return $"{chosenSpeed}x";
            }

            double effectiveSpeed = chosenSpeed * ratio;
            return $"{chosenSpeed}x (running at {effectiveSpeed:0.0}x)";
        }

        private void RefreshHud()
        {
            if (_dateLabel == null)
            {
                return;
            }

            GameDate date = _simulation.Clock.CurrentDate;
            _dateLabel.text = $"{date}, {date.ToClockString(false)}";
            _speedLabel.text = _paused ? "Paused" : FormatSpeedLabel();

            if (_treasuryLabel != null && _peopleModule != null)
            {
                string treasuryText = $"Treasury: {PeopleModule.FormatTenthCopper(_peopleModule.TreasuryTenthCopper)}";
                if (_jobsModule != null && _jobsModule.TotalDebtTenthCopper > 0)
                {
                    treasuryText += $" (debt: {PeopleModule.FormatTenthCopper(_jobsModule.TotalDebtTenthCopper)})";
                }

                _treasuryLabel.text = treasuryText;
            }

            // R14: Zones and Discoveries only make sense once there's a kingdom to draw zones in or discover things about.
            DisplayStyle foundedButtonsDisplay = _buildingsModule != null && _buildingsModule.IsFounded ? DisplayStyle.Flex : DisplayStyle.None;
            if (_zonesButton != null)
            {
                _zonesButton.style.display = foundedButtonsDisplay;
            }

            if (_discoveriesButton != null)
            {
                _discoveriesButton.style.display = foundedButtonsDisplay;
            }

            if (_resourcesButton != null)
            {
                _resourcesButton.style.display = foundedButtonsDisplay;
            }

            if (_overlaysButton != null)
            {
                _overlaysButton.style.display = foundedButtonsDisplay;
            }

            if (_peopleButton != null)
            {
                _peopleButton.style.display = foundedButtonsDisplay;
            }

            if (_jobsButton != null)
            {
                _jobsButton.style.display = foundedButtonsDisplay;
            }

            if (_buildButton != null)
            {
                _buildButton.style.display = foundedButtonsDisplay;
            }
        }

        #region IPresentationCommands

        public void SetPaused(bool paused)
        {
            if (!paused && IsBlockedByPendingQuestion())
            {
                // Can't unpause while a question is pending and the pause setting is on.
                return;
            }

            _paused = paused;
            RefreshHud();
        }

        public void SetSpeed(int speed)
        {
            _speed = (SimSpeed)Mathf.Clamp(speed, 1, 3);
            RefreshHud();
        }

        /// <summary>For tests: fast-forwards the tick accumulator so a long real-time test covers the same in-game time in far less wall-clock time (see _testTimeMultiplier). 1 means no change.</summary>
        public void SetTestTimeMultiplierForTesting(double multiplier)
        {
            _testTimeMultiplier = multiplier;
        }

        public string Save(string name)
        {
            try
            {
                string path = Path.Combine(_savesFolder, name + ".sav");
                using var stream = File.Create(path);
                var headerInfo = new SaveHeaderInfo
                {
                    GameVersion = Application.version,
                    KingdomName = "Kingdom",
                    Population = _simulation.Entities.Count,
                    Sources = SourceManifestReader.ReadAll(ResolveSourceFolders()),
                    SavedAtUtc = DateTime.UtcNow
                };

                GameSave.Save(_simulation, headerInfo, stream);
                return $"Saved to '{path}' ({_simulation.Clock.CurrentDate}).";
            }
            catch (Exception ex)
            {
                return $"Save failed: {ex.Message}";
            }
        }

        public string Load(string name)
        {
            string path = Path.Combine(_savesFolder, name + ".sav");
            if (!File.Exists(path))
            {
                return $"No save named '{name}'.\nAvailable saves:\n{ListSaves()}";
            }

            try
            {
                SaveHeader header;
                using (var headerStream = File.OpenRead(path))
                {
                    header = SaveFile.ReadHeader(headerStream);
                }

                IModule[] modules = ModuleCatalog.CreateModules();
                var contentAssetProblems = new List<ContentValidationProblem>();
                ZonesModule previousZonesModule = _zonesModule;
                PeopleModule previousPeopleModule = _peopleModule;
                ResourcesModule previousResourcesModule = _resourcesModule;
                JobsModule previousJobsModule = _jobsModule;

                using var stream = File.OpenRead(path);
                (Simulation loaded, LoadReport report) = GameSave.Load(stream, ResolveSourceFolders(), modules, ErrorMode.Development, logSink: this, contentAssets: LoadContentAssetDefinitions(contentAssetProblems), contentAssetProblems: contentAssetProblems);

                _simulation = loaded;
                _gameOverScreen?.RemoveFromHierarchy();
                _gameOverScreen = null;
                _mapModule = modules.OfType<MapModule>().First();
                _fogModule = modules.OfType<FogModule>().First();
                _buildingsModule = modules.OfType<BuildingsModule>().First();
                _zonesModule = modules.OfType<ZonesModule>().First();
                _pondsModule = modules.OfType<PondsModule>().First();
                _looseItemsModule = modules.OfType<LooseItemsModule>().First();
                _peopleModule = modules.OfType<PeopleModule>().First();
                if (_discoveryModule != null)
                {
                    _discoveryModule.Discovered -= OnDiscovered;
                }

                _discoveryModule = modules.OfType<DiscoveryModule>().First();
                _resourcesModule = modules.OfType<ResourcesModule>().First();
                _jobsModule = modules.OfType<JobsModule>().First();
                _constructionModule = modules.OfType<ConstructionModule>().First();
                WireUpPersonDecisionLog();
                ForceZoningPaintLogOnInEditor();
                WireUpDiscoveryNotifications();
                WireUpZoneMoveNotifications(previousZonesModule);
                WireUpResourceFoundNotifications(previousResourcesModule, previousPeopleModule);
                WireUpJobsGameOver(previousJobsModule);
                _discoveriesWindow?.Rebind(_discoveryModule, _simulation.Content);
                _resourcesWindow?.Rebind(_resourcesModule, _zonesModule, _simulation.Content);
                _peopleWindow?.Rebind(_peopleModule, _jobsModule);
                _jobsWindow?.Rebind(_jobsModule, _peopleModule, _simulation.Content);
                _buildWindow?.Rebind(_constructionModule, _simulation.Content);
                _buildPlacement?.Rebind(_constructionModule, _mapModule);
                _constructionSitePresenter?.Rebind(_constructionModule, _fogModule);
                BuiltInConsoleCommands.RegisterAll(_simulation, this, this);
                _cameraController?.Rebind(_simulation.Settings, _mapModule);
                _debugWindow?.Rebind(_mapModule, _fogModule, _cameraController);
                _worldMapView?.Rebind(_mapModule, _pondsModule, _fogModule, _simulation.Settings);
                _personPresenter?.Rebind(_peopleModule, _mapModule, _simulation.Settings);
                _pondsPresenter?.Rebind(_pondsModule, _mapModule, _fogModule, _simulation.Settings);
                _zonePresenter?.Rebind(_simulation.Content, _mapModule);
                _zonePresenter?.Rebuild(_zonesModule);
                _stockpileStackPresenter?.Rebind(_simulation.Content, _simulation.Settings);
                _stockpileStackPresenter?.Rebuild(_zonesModule);
                _stockpileStackPresenter?.SetIconsVisible(_itemIconsOverlayVisible);
                _looseItemPresenter?.Rebind(_simulation.Content, _simulation.Settings, _mapModule);
                _looseItemPresenter?.Rebuild(_looseItemsModule);
                _looseItemPresenter?.SetIconsVisible(_itemIconsOverlayVisible);
                _zoningMenu?.Rebind(_mapModule, _zonesModule, _simulation.Content, _simulation.Settings);
                _worldSelection?.Rebind(_peopleModule, _jobsModule, _mapModule, _buildingsModule, _zonesModule, _pondsModule, _looseItemsModule, _constructionModule, _fogModule, _simulation.Content);
                _buildingPresenter?.Rebuild(_buildingsModule, _fogModule);
                ShowSiteMarkerIfNotFounded();
                BuildCheatMenu();
                _debugWindow?.RebuildCheatsStructure();
                RefreshHud();
                RefreshZoneVisibility();

                var sb = new StringBuilder();
                sb.Append($"Loaded '{name}': {header.KingdomName}, {header.InGameDate}, tick {header.CurrentTick}, population {header.Population}.");

                var warnings = new List<string>(report.SourceDifferences);
                warnings.AddRange(report.NewerSectionVersions);
                if (report.ModulesStartingFresh.Count > 0)
                {
                    warnings.Add($"Modules starting fresh: {string.Join(", ", report.ModulesStartingFresh)}");
                }

                if (warnings.Count > 0)
                {
                    sb.Append("\nWarnings:");
                    foreach (string warning in warnings)
                    {
                        sb.Append("\n  ").Append(warning);
                    }
                }

                return sb.ToString();
            }
            catch (Exception ex)
            {
                return $"Load failed: {ex.Message}";
            }
        }

        public string ListSaves()
        {
            if (!Directory.Exists(_savesFolder))
            {
                return "(no saves)";
            }

            string[] files = Directory.GetFiles(_savesFolder, "*.sav").OrderBy(f => f, StringComparer.Ordinal).ToArray();
            if (files.Length == 0)
            {
                return "(no saves)";
            }

            var lines = new List<string>();
            foreach (string file in files)
            {
                string name = Path.GetFileNameWithoutExtension(file);
                try
                {
                    using var stream = File.OpenRead(file);
                    SaveHeader header = SaveFile.ReadHeader(stream);
                    lines.Add($"{name} - saved {header.SavedAtUtc:yyyy-MM-dd HH:mm:ss} UTC, in-game date {header.InGameDate}");
                }
                catch (Exception ex)
                {
                    lines.Add($"{name} - unreadable ({ex.Message})");
                }
            }

            return string.Join("\n", lines);
        }

        /// <summary>No console to filter yet (see R0); kept so the "logs" built-in command has somewhere to go.</summary>
        public string SetLogFilter(string mode)
        {
            switch (mode)
            {
                case "on":
                    return "Logs on.";
                case "off":
                    return "Logs off.";
                case "errors":
                    return "Logs limited to errors and warnings.";
                default:
                    return "Usage: logs <on|off|errors>";
            }
        }

        #endregion

        #region ILogSink

        public void Log(string message) => Debug.Log(message);

        #endregion
    }
}
