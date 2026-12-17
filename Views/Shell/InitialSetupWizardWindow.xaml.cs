using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using TWChatOverlay.Models;
using TWChatOverlay.Services;
using TWChatOverlay.ViewModels;

namespace TWChatOverlay.Views
{
    public partial class InitialSetupWizardWindow : Window
    {
        private sealed record WizardStep(string Title);

        /// <summary>왼쪽 단계 목록의 한 줄.</summary>
        private sealed record WizardStepRow(int Number, string Title, bool IsPassed, bool IsCurrent);

        // 채팅창 위치 설정 단계는 잠금 해제 모드(창 편집)로 대체되어 제거됨
        private readonly List<WizardStep> _steps = new()
        {
            new("채팅 로그 위치"),
            new("채팅창"),
            new("외치기"),
            new("키워드 알림"),
            new("경험치 추적"),
            new("던전 도우미"),
            new("아이템 획득 알림"),
            new("버프 추적"),
            new("필드 보스 알림"),
            new("일일/주간 컨텐츠")
        };

        private int _stepIndex;
        private readonly ChatSettings _settings;
        private readonly MainWindow? _mainWindow;
        private bool _shoutPreviewEnabled;

        private UIElement? _dailyWeeklyStepContent;
        private SettingsView? _embeddedSettings;

        public event EventHandler<bool>? WizardFinished;
        public event EventHandler<string>? LogPathConfirmed;

        public InitialSetupWizardWindow(ChatSettings settings, MainWindow? mainWindow)
        {
            InitializeComponent();
            WindowFontService.Apply(this);
            _settings = settings;
            _mainWindow = mainWindow;
            if (!_settings.InitialSetupWizardCompleted)
            {
                // 진짜 최초 실행(설정 파일 없음)에만 공장 기본 설정을 시작값으로 적용한다.
                // 건너뛰기 후 재실행에서 또 적용하면 그 사이 사용자가 바꾼 설정이 초기화되기 때문.
                if (_mainWindow?.SettingsFileMissingOnStartup == true)
                {
                    try { _mainWindow.SettingsViewModelInstance.ApplyFactoryDefaultsForWizard(); }
                    catch (Exception ex) { AppLogger.Warn("Failed to apply factory defaults for setup wizard.", ex); }
                }
                ResetInitialWindowPositionsToOrigin();
                ConfigService.SaveDeferred(_settings);
            }
            RenderStep();
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                }
                catch { }
            }
        }

        private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            SkipButton_Click(sender, e);
        }

        private void RenderStep()
        {
            _stepIndex = Math.Max(0, Math.Min(_steps.Count - 1, _stepIndex));
            WizardStep step = _steps[_stepIndex];

            StepTitleText.Text = step.Title;
            ProgressText.Text = $"{_stepIndex + 1} / {_steps.Count}";
            StepList.ItemsSource = _steps
                .Select((item, index) => new WizardStepRow(index + 1, item.Title, index < _stepIndex, index == _stepIndex))
                .ToList();
            PrevButton.IsEnabled = _stepIndex > 0;
            NextButton.Visibility = _stepIndex == _steps.Count - 1 ? Visibility.Collapsed : Visibility.Visible;
            FinishButton.Visibility = _stepIndex == _steps.Count - 1 ? Visibility.Visible : Visibility.Collapsed;

            UpdateStepSpecificPreviews();

            // 임베드된 설정 패널은 같은 인스턴스를 재사용하므로 불필요한 재장착(Unloaded/Loaded)을 피한다
            UIElement content = BuildStepContent(_stepIndex);
            if (!ReferenceEquals(StepContentHost.Content, content))
                StepContentHost.Content = content;
        }

        private void UpdateStepSpecificPreviews()
        {
            // 외치기 단계에서만 외치기 위치 미리보기를 표시 (설정 화면에는 없는 마법사 전용 보조)
            bool shouldShowShoutPreview = _stepIndex == 2;
            if (shouldShowShoutPreview != _shoutPreviewEnabled)
            {
                _shoutPreviewEnabled = shouldShowShoutPreview;
                try
                {
                    if (_shoutPreviewEnabled)
                        AppServices.Get<ShoutToastService>().ShowPositionPreview(_settings, force: true);
                    else
                        AppServices.Get<ShoutToastService>().ClosePositionPreview(_settings);
                }
                catch (Exception ex)
                {
                    AppLogger.Warn("Failed to toggle shout position preview in setup wizard.", ex);
                }
            }

            // 임베드되지 않는 단계(로그 위치·일일/주간)에서는 추가 기능 미리보기를 정리한다
            if (_stepIndex == 0 || _stepIndex == _steps.Count - 1)
                _embeddedSettings?.EndWizardPanelMode();
        }

        private UIElement BuildStepContent(int stepIndex)
        {
            // 1~8단계는 실제 설정 화면 패널을 그대로 임베드한다 (설정과 마법사의 이중 관리 제거)
            return stepIndex switch
            {
                0 => BuildLogPathStepContent(),
                1 => GetEmbeddedSettingsPanel("Chat"),
                2 => GetEmbeddedSettingsPanel("Shout"),
                3 => GetEmbeddedSettingsPanel("Keyword"),
                4 => GetEmbeddedSettingsPanel("Exp"),
                5 => GetEmbeddedSettingsPanel("Dungeon"),
                6 => GetEmbeddedSettingsPanel("Item"),
                7 => GetEmbeddedSettingsPanel("Buff"),
                8 => GetEmbeddedSettingsPanel("Boss"),
                9 => BuildDailyWeeklyStepContent(),
                _ => new TextBlock { Text = "준비 중" }.Themed(TextBlock.ForegroundProperty, "TextBrush")
            };
        }

        /// <summary>
        /// 설정 화면(SettingsView)의 실제 패널을 마법사 단계로 임베드한다.
        /// 같은 인스턴스를 재사용하며 ShowWizardPanel이 해당 패널만 표시한다.
        /// </summary>
        private SettingsView GetEmbeddedSettingsPanel(string navKey)
        {
            if (_embeddedSettings == null)
            {
                _embeddedSettings = new SettingsView();
                if (_mainWindow != null)
                    _embeddedSettings.DataContext = _mainWindow.SettingsViewModelInstance;
            }

            _embeddedSettings.ShowWizardPanel(navKey);
            return _embeddedSettings;
        }

        private UIElement BuildLogPathStepContent()
        {
            var label = new TextBlock { Text = "채팅 로그 폴더", FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

            var pathBox = new TextBox();
            pathBox.SetBinding(TextBox.TextProperty, new Binding(nameof(ChatSettings.ChatLogFolderPath)) { Source = _settings, Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });

            var browseButton = new Button { Content = "찾아보기", Width = 84, Height = 32, Padding = new Thickness(0), FontSize = 12, Margin = new Thickness(8, 0, 0, 0) };
            browseButton.SetResourceReference(StyleProperty, "SecondaryButtonStyle");
            browseButton.Click += (_, _) =>
            {
                var dialog = new Microsoft.Win32.OpenFolderDialog
                {
                    Title = "채팅 로그 폴더를 선택하세요",
                    InitialDirectory = string.IsNullOrWhiteSpace(_settings.ChatLogFolderPath) ? @"C:\Nexon\TalesWeaver\ChatLog" : _settings.ChatLogFolderPath
                };
                if (dialog.ShowDialog(this) == true)
                {
                    _settings.ChatLogFolderPath = dialog.FolderName;
                }
            };

            var row = new DockPanel();
            DockPanel.SetDock(browseButton, Dock.Right);
            row.Children.Add(browseButton);
            row.Children.Add(pathBox);

            var hint = new TextBlock { Text = "경로 저장은 완료 시 자동 반영됩니다.", FontSize = 12, Margin = new Thickness(0, 8, 0, 0) };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "SettingsHintTextBrush");

            var content = new StackPanel();
            content.Children.Add(label);
            content.Children.Add(row);
            content.Children.Add(hint);

            Border card = MakeCard(content);
            card.VerticalAlignment = VerticalAlignment.Top;
            card.Margin = new Thickness(0, 0, 6, 0);
            return card;
        }

        private static Border MakeCard(UIElement content)
        {
            var card = new Border { Padding = new Thickness(16, 14, 16, 14), CornerRadius = new CornerRadius(12), Child = content };
            card.SetResourceReference(Border.BackgroundProperty, "OverlayTileBackgroundBrush");
            return card;
        }

        private UIElement BuildDailyWeeklyStepContent()
        {
            _dailyWeeklyStepContent ??= CreateDailyWeeklyChecklistStep();
            return _dailyWeeklyStepContent;
        }

        private UIElement CreateDailyWeeklyChecklistStep()
        {
            var root = new Grid { Margin = new Thickness(0, 0, 6, 14) };
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var left = new StackPanel();
            var middle = new StackPanel();
            var right = new StackPanel();

            AddSectionTitle(left, "일일 컨텐츠");
            AddDungeonChecks(left, new[]
            {
                ("혼란한 대지", "혼란한 대지"),
                ("색을 잃은 땅", "색을 잃은 땅"),
                ("채굴장", "채굴장"),
                ("에타 일일 도전 과제", "에타 일일 도전 과제"),
                ("에타의 의지 퀘스트", "에타의 의지 퀘스트"),
                ("갈망하는 즐거움", "갈망하는 즐거움"),
                ("추종하는 환희(일반)", "추종하는 환희(일반)"),
                ("추종하는 환희(어려움)", "추종하는 환희(어려움)"),
                ("응시하는 슬픔(일반)", "응시하는 슬픔(일반)"),
                ("응시하는 슬픔(어려움)", "응시하는 슬픔(어려움)"),
                ("환희의 잔상", "환희의 잔상")
            });

            AddSectionTitle(middle, "주간 컨텐츠");
            AddSubgroup(middle, "머큐리얼");
            AddDungeonChecks(middle, new[]
            {
                ("머큐리얼 코어 마스터 던전", "머큐리얼 코어 마스터"),
                ("머큐리얼 주간", "머큐리얼 주간")
            });

            AddSubgroup(middle, "어비스");
            AddDungeonChecks(middle, new[]
            {
                ("어비스 코어 마스터 던전", "어비스 코어 마스터"),
                ("어비스 지옥", "어비스 지옥"),
                ("심연의 보물창고", "심연의 보물창고"),
                ("차원의 틈", "차원의 틈"),
                ("이터널 플로어", "이터널 플로어")
            });

            AddSubgroup(middle, "이클립스");
            AddDungeonChecks(middle, new[]
            {
                ("이클립스 코어 마스터 던전", "이클립스 코어 마스터"),
                ("이클립스 보스", "이클립스 보스"),
                ("이클립스 토벌전", "이클립스 토벌전"),
                ("보급품 탈환", "보급품 탈환"),
                ("훈련소", "훈련소"),
                ("별동대", "별동대"),
                ("아페티리아 EX", "아페티리아 EX"),
                ("아페티리아", "아페티리아"),
                ("최후의 결전", "최후의 결전")
            });

            AddSectionTitle(right, "기타 지역");
            AddDungeonChecks(right, new[]
            {
                ("코어 던전", "코어 던전"),
                ("발굴지", "발굴지"),
                ("렐릭", "렐릭"),
                ("청소 아르바이트", "청소 아르바이트"),
                ("프라바 방어전", "프라바 방어전"),
                ("베스티지", "베스티지"),
                ("오를리 방어전 지옥", "오를리 방어전 지옥"),
                ("카타콤 지옥", "카타콤 지옥"),
                ("신조의 둥지 어려움", "신조의 둥지 어려움"),
                ("시오칸 하임 보스 토벌전", "시오칸 하임 보스 토벌전"),
                ("시오칸 하임 오딘 전면전", "시오칸 하임 오딘 전면전"),
                ("어밴던로드", "어밴던로드")
            });

            UIElement[] columns = { left, middle, right };
            for (int i = 0; i < columns.Length; i++)
            {
                Border card = MakeCard(columns[i]);
                card.Padding = new Thickness(12, 10, 12, 10);
                card.Margin = new Thickness(i == 0 ? 0 : 10, 0, 0, 0);
                Grid.SetColumn(card, i);
                root.Children.Add(card);
            }

            return new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = root
            };
        }

        private void AddSectionTitle(Panel parent, string title)
        {
            parent.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 6)
            }.Themed(TextBlock.ForegroundProperty, "TextBrush"));
        }

        private void AddSubgroup(Panel parent, string title)
        {
            parent.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 8, 0, 2)
            }.Themed(TextBlock.ForegroundProperty, "OverlayMutedTextBrush"));
        }

        private void AddDungeonChecks(Panel parent, IEnumerable<(string label, string key)> items)
        {
            foreach (var (label, key) in items)
            {
                if (!_settings.DungeonItemConfigs.TryGetValue(key, out var cfg))
                {
                    cfg = new DungeonItemConfig { IsEnabled = true };
                    _settings.DungeonItemConfigs[key] = cfg;
                }

                parent.Children.Add(CreateToggleListRow(label, cfg.IsEnabled,
                    v => SetDungeonItemEnabled(key, v)));
            }
        }


        /// <summary>목록형 토글 행: 라벨 왼쪽 + 토글 스위치 오른쪽 — 설정 화면과 같은 스타일.</summary>
        private static UIElement CreateToggleListRow(string label, bool initial, Action<bool> setValue)
        {
            var toggle = new CheckBox { VerticalAlignment = VerticalAlignment.Center, IsChecked = initial };
            toggle.SetResourceReference(FrameworkElement.StyleProperty, "ToggleSwitchCheckBoxStyle");
            toggle.Checked += (_, _) => setValue(true);
            toggle.Unchecked += (_, _) => setValue(false);

            var dock = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            DockPanel.SetDock(toggle, Dock.Right);
            dock.Children.Add(toggle);
            dock.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            }.Themed(TextBlock.ForegroundProperty, "TextBrush"));
            return dock;
        }

        private void SetDungeonItemEnabled(string key, bool enabled)
        {
            SetDungeonItemEnabledRecursive(key, enabled, new HashSet<string>(StringComparer.Ordinal));
        }

        private void SetDungeonItemEnabledRecursive(string key, bool enabled, HashSet<string> visited)
        {
            if (!visited.Add(key))
                return;

            if (_settings.DungeonItemConfigs.TryGetValue(key, out var cfg))
            {
                cfg.IsEnabled = enabled;
                _settings.DungeonItemConfigs[key] = cfg;
            }

            foreach (string child in GetDungeonChildKeys(key))
            {
                SetDungeonItemEnabledRecursive(child, enabled, visited);
            }
        }

        private static IEnumerable<string> GetDungeonChildKeys(string key)
        {
            return key switch
            {
                "어밴던로드" => new[] { "필멸의 땅", "카디프", "오를란느" },
                "이클립스 보스" => new[] { "로카고스", "에토스", "체리아", "마티아", "티로로스", "라이코스" },
                "이클립스 코어 마스터" => new[] { "로카고스 코어 마스터", "에토스 코어 마스터", "체리아 코어 마스터", "마티아 코어 마스터", "라이코스 코어 마스터", "티로로스 코어 마스터" },
                "어비스 코어 마스터" => new[] { "심층Ⅰ 코어 마스터", "심층Ⅱ 코어 마스터", "심층Ⅲ 코어 마스터" },
                "어비스 지옥" => new[] { "어비스 - 심층Ⅰ", "어비스 - 심층Ⅱ", "어비스 - 심층Ⅲ" },
                "머큐리얼 코어 마스터" => new[] { "샐리온 코어 마스터 던전", "샐레아나 코어 마스터 던전", "실라이론 코어 마스터 던전", "실반 코어 마스터 던전", "루미너스 코어 마스터 던전" },
                "머큐리얼 주간" => new[] { "샐리온", "샐레아나", "실라이론", "실반", "루미너스", "루미너스(EX)" },
                _ => Array.Empty<string>()
            };
        }

        /// <summary>
        /// 최초 실행 시 모든 창 좌표를 0,0으로 되돌린다. 창 목록은 설정 화면 '창 위치'와 같은 카탈로그를 쓴다.
        /// 카탈로그는 알림 표시 위치 통합 여부로 알림 항목을 가리므로 두 상태를 합쳐 전체를 돈다.
        /// </summary>
        private void ResetInitialWindowPositionsToOrigin()
        {
            var otherMode = new ChatSettings { UnifiedToastStack = !_settings.UnifiedToastStack };
            var entries = WindowPositionCatalog.VisibleFor(_settings)
                .Concat(WindowPositionCatalog.VisibleFor(otherMode))
                .Distinct();
            foreach (WindowPositionEntry entry in entries)
                entry.Write(_settings, 0.0, 0.0);

            // 카탈로그에 없는 서브 채팅창 크기·열림 상태
            _settings.ChatCloneWindow1Width = null;
            _settings.ChatCloneWindow1Height = null;
            _settings.ChatCloneWindow2Width = null;
            _settings.ChatCloneWindow2Height = null;
            _settings.ChatCloneWindow1IsOpen = false;
            _settings.ChatCloneWindow2IsOpen = false;
        }

        private void PrevButton_Click(object sender, RoutedEventArgs e)
        {
            _stepIndex--;
            RenderStep();
        }

        private void NextButton_Click(object sender, RoutedEventArgs e)
        {
            if (_stepIndex == 0)
            {
                LogPathConfirmed?.Invoke(this, _settings.ChatLogFolderPath ?? string.Empty);
            }

            _stepIndex++;
            RenderStep();
        }


        private void SkipButton_Click(object sender, RoutedEventArgs e)
        {
            try { AppServices.Get<ShoutToastService>().ClosePositionPreview(_settings); } catch { }
            try { _embeddedSettings?.EndWizardPanelMode(); } catch { }
            ConfigService.Save(_settings);
            WizardFinished?.Invoke(this, false);
            Close();
        }

        private void FinishButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                AppServices.Get<ShoutToastService>().ClosePositionPreview(_settings);
                _embeddedSettings?.EndWizardPanelMode();
                ApplyExperienceLimitStateFromWizard();
                ConfigService.Save(_settings);
            }
            catch
            {
            }

            WizardFinished?.Invoke(this, true);
            Close();
        }

        private void ApplyExperienceLimitStateFromWizard()
        {
            // 임베드된 설정 화면의 VM을 재사용하고, 없으면(추가 기능 단계를 건너뜀) 일회용으로 만들어 즉시 해제
            var vm = _embeddedSettings?.AddonViewModelInstance;
            if (vm != null)
            {
                vm.ApplyExperienceLimitStateFromSettings();
                return;
            }

            var temp = new AddonViewModel(_settings);
            try { temp.ApplyExperienceLimitStateFromSettings(); }
            finally { temp.Detach(); }
        }

        protected override void OnClosed(EventArgs e)
        {
            try { AppServices.Get<ShoutToastService>().ClosePositionPreview(_settings); } catch { }
            try { _embeddedSettings?.EndWizardPanelMode(); } catch { }
            base.OnClosed(e);
        }
    }
}
