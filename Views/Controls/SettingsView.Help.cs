using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// 설정 화면의 '미리보기 도움말' 칸 연결. 화면을 열면 그 화면의 기본 도움말을, 항목에 마우스나 초점이 머물면
    /// 그 항목의 도움말을 보이고, 마우스가 떠나도 마지막에 고른 항목을 그대로 둔다.
    /// </summary>
    public partial class SettingsView
    {
        /// <summary>마우스가 지나가는 동안 도움말이 깜빡이지 않게 이만큼 머물러야 바꾼다.</summary>
        private static readonly TimeSpan HelpHoverDelay = TimeSpan.FromMilliseconds(120);

        private readonly DispatcherTimer _helpTimer = new() { Interval = HelpHoverDelay };
        private FrameworkElement? _helpCandidate;
        private FrameworkElement? _helpRow;

        private void InitializeHelpPane()
        {
            _helpTimer.Tick += (_, _) =>
            {
                _helpTimer.Stop();
                if (_helpCandidate != null)
                    ShowHelpFor(_helpCandidate);
            };
            PanelStack.MouseMove += (_, e) => QueueHelp(e.OriginalSource as DependencyObject, immediate: false);
            PanelStack.MouseLeave += (_, _) =>
            {
                _helpTimer.Stop();
                _helpCandidate = null;
            };
            PanelStack.GotKeyboardFocus += (_, e) => QueueHelp(e.OriginalSource as DependencyObject, immediate: true);
            // 화면 안의 분할 탭을 바꾸면 보던 항목이 사라지므로 그 화면의 기본 도움말로 돌아간다
            PanelStack.AddHandler(System.Windows.Controls.Primitives.ToggleButton.CheckedEvent, new RoutedEventHandler((_, e) =>
            {
                if (e.OriginalSource is RadioButton tab && tab.Style == (Style)FindResource("SettingsTabStyle"))
                    ShowPageHelp();
            }));
            Unloaded += (_, _) => _helpTimer.Stop();
        }

        /// <summary>지금 화면의 기본 도움말.</summary>
        private void ShowPageHelp()
        {
            _helpTimer.Stop();
            _helpCandidate = null;
            SetHelpRow(null);
            HelpPane.ShowTopic(PageHelpKey());
        }

        private string PageHelpKey()
        {
            if (NavShout.IsChecked == true) return "page.shout";
            if (NavDisplay.IsChecked == true) return "page.display";
            if (NavHotkeys.IsChecked == true) return "page.hotkeys";
            if (NavPresets.IsChecked == true) return "page.profiles";
            if (NavSystem.IsChecked == true) return "page.system";
            if (NavAddonKeyword.IsChecked == true) return "page.keyword";
            if (NavAddonExp.IsChecked == true) return "page.exp";
            if (NavAddonDungeon.IsChecked == true) return "page.dungeon";
            if (NavAddonItem.IsChecked == true) return "page.item";
            if (NavAddonBuff.IsChecked == true) return "buff.tracker";
            if (NavAddonBoss.IsChecked == true) return "boss.alert";
            return "page.chat";
        }

        private void QueueHelp(DependencyObject? source, bool immediate)
        {
            FrameworkElement? target = FindHelpTarget(source);
            if (target == null || ReferenceEquals(target, _helpCandidate))
                return;

            _helpCandidate = target;
            _helpTimer.Stop();
            if (immediate)
                ShowHelpFor(target);
            else
                _helpTimer.Start();
        }

        /// <summary>마우스 아래(또는 초점)에서 위로 올라가며 설정 행이나 도움말 키가 붙은 카드를 찾는다.</summary>
        private FrameworkElement? FindHelpTarget(DependencyObject? element)
        {
            var rowStyle = (Style)FindResource("SettingsRowStyle");
            while (element != null && !ReferenceEquals(element, PanelStack))
            {
                if (element is FrameworkElement item && (item.Style == rowStyle || SettingsHelp.GetTopic(item) != null))
                    return item;
                element = ParentOf(element);
            }
            return null;
        }

        /// <summary>그 항목의 도움말을 보인다. 설명이 따로 없는 행은 바로 위 행, 그것도 없으면 카드의 설명을 쓴다.</summary>
        private void ShowHelpFor(FrameworkElement target)
        {
            string? key = SettingsHelp.GetTopic(target) ?? TopicOfPreviousRow(target);
            for (DependencyObject? parent = ParentOf(target); key == null && parent != null && !ReferenceEquals(parent, PanelStack); parent = ParentOf(parent))
                key = SettingsHelp.GetTopic(parent);

            bool isRow = target.Style == (Style)FindResource("SettingsRowStyle");
            SetHelpRow(isRow && key != null ? target : null);
            HelpPane.ShowTopic(key ?? PageHelpKey());
        }

        private static string? TopicOfPreviousRow(FrameworkElement row)
        {
            if (row.Parent is not Panel panel)
                return null;

            int index = panel.Children.IndexOf(row);
            return panel.Children.OfType<FrameworkElement>()
                .Take(index)
                .Select(SettingsHelp.GetTopic)
                .LastOrDefault(topic => topic != null);
        }

        private void SetHelpRow(FrameworkElement? row)
        {
            if (ReferenceEquals(row, _helpRow))
                return;
            if (_helpRow != null)
                SettingsHelp.SetIsCurrent(_helpRow, false);
            _helpRow = row;
            if (row != null)
                SettingsHelp.SetIsCurrent(row, true);
        }

        private static DependencyObject? ParentOf(DependencyObject element)
            => element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
    }
}
