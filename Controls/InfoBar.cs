// Adapted from ModernWpf InfoBar (MIT), commit 23555a6c00623b2f80e67f20d7f1df49a1d28ad8.
// This is a local compatibility subset, not a control supplied by ModernWpfUI 0.9.7.
// See Resources/ModernWpf.InfoBar.LICENSE.txt for provenance and scope.
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace uYouWin.Controls
{
    public enum InfoBarSeverity { Informational, Success, Warning, Error }

    [TemplatePart(Name = "CloseButton", Type = typeof(Button))]
    public class InfoBar : Control
    {
        public static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register(
            nameof(IsOpen), typeof(bool), typeof(InfoBar), new PropertyMetadata(false, OnStatusChanged));
        public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
            nameof(Message), typeof(string), typeof(InfoBar), new PropertyMetadata(string.Empty, OnStatusChanged));
        public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
            nameof(Title), typeof(string), typeof(InfoBar), new PropertyMetadata(string.Empty, OnStatusChanged));
        public static readonly DependencyProperty SeverityProperty = DependencyProperty.Register(
            nameof(Severity), typeof(InfoBarSeverity), typeof(InfoBar), new PropertyMetadata(InfoBarSeverity.Informational, OnStatusChanged));
        public static readonly DependencyProperty IsClosableProperty = DependencyProperty.Register(
            nameof(IsClosable), typeof(bool), typeof(InfoBar), new PropertyMetadata(true));

        public bool IsOpen { get => (bool)GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }
        public string Message { get => (string)GetValue(MessageProperty); set => SetValue(MessageProperty, value); }
        public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
        public InfoBarSeverity Severity { get => (InfoBarSeverity)GetValue(SeverityProperty); set => SetValue(SeverityProperty, value); }
        public bool IsClosable { get => (bool)GetValue(IsClosableProperty); set => SetValue(IsClosableProperty, value); }

        private Button _closeButton;

        public override void OnApplyTemplate()
        {
            if (_closeButton != null) _closeButton.Click -= OnCloseButtonClick;
            base.OnApplyTemplate();
            _closeButton = GetTemplateChild("CloseButton") as Button;
            if (_closeButton != null) _closeButton.Click += OnCloseButtonClick;
        }

        private void OnCloseButtonClick(object sender, RoutedEventArgs e)
        {
            SetCurrentValue(IsOpenProperty, false);
        }

        private static void OnStatusChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            var owner = (InfoBar)sender;
            var peer = FrameworkElementAutomationPeer.FromElement(owner);
            if (peer == null) return;
            peer.InvalidatePeer();
            if (owner.IsOpen) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new InfoBarAutomationPeer(this);

        private sealed class InfoBarAutomationPeer : FrameworkElementAutomationPeer
        {
            public InfoBarAutomationPeer(InfoBar owner) : base(owner) { }
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.StatusBar;
            protected override string GetClassNameCore() => nameof(InfoBar);
            protected override bool IsControlElementCore() => ((InfoBar)Owner).IsOpen;
            protected override string GetNameCore()
            {
                var explicitName = base.GetNameCore();
                var owner = (InfoBar)Owner;
                return string.IsNullOrEmpty(explicitName) ? (owner.Title + " " + owner.Message).Trim() : explicitName;
            }
        }
    }
}
