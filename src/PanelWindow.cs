using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace TaskbarUsage
{
    sealed class BarElement : FrameworkElement
    {
        readonly Pace pace; readonly Settings settings; readonly Theme theme;
        public BarElement(Pace p, Settings s, Theme t) { pace = p; settings = s; theme = t; Height = 13; }
        protected override void OnRender(DrawingContext dc) { Draw.Bar(dc, new Rect(0, 3, ActualWidth, 7), pace, settings, theme, 3, VisualTreeHelper.GetDpi(this).DpiScaleX); }
    }

    /// <summary>The panel that opens on click: forecast in words, and settings.</summary>
    sealed class PanelWindow : Window
    {
        const double PanelWidth = 340, Shadow = 14;
        readonly StackPanel accountsPanel = new StackPanel(), settingsPanel = new StackPanel();
        readonly Border card, shadow;
        readonly Button settingsLink;
        readonly Settings settings;
        readonly Action changed, refresh, quit;
        readonly Func<bool> getStartup;
        readonly Action<bool> setStartup;
        Theme theme;
        ControlTemplate switchTemplate;
        double left, bottom;

        public PanelWindow(Settings s, Action changed, Action refresh, Action quit, Func<bool> getStartup, Action<bool> setStartup)
        {
            settings = s; this.changed = changed; this.refresh = refresh; this.quit = quit;
            this.getStartup = getStartup; this.setStartup = setStartup;
            Title = "Taskbar Usage AI";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
            AllowsTransparency = true; Background = Brushes.Transparent;
            Width = PanelWidth + 2 * Shadow; SizeToContent = SizeToContent.Height;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            UseLayoutRounding = true;

            settingsLink = Link("Settings", ToggleSettings);
            var footer = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 14, 0, 0) };
            Button quitLink = Link("Quit", quit), refreshLink = Link("Refresh", refresh);
            DockPanel.SetDock(quitLink, Dock.Right);
            footer.Children.Add(quitLink);
            footer.Children.Add(settingsLink);
            refreshLink.Margin = new Thickness(18, 0, 0, 0);
            footer.Children.Add(refreshLink);

            settingsPanel.Visibility = Visibility.Collapsed;
            var stack = new StackPanel();
            stack.Children.Add(accountsPanel); stack.Children.Add(settingsPanel); stack.Children.Add(footer);
            card = new Border
            {
                Margin = new Thickness(Shadow), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 14, 16, 14), Child = stack
            };
            // Behind the card, not on it: an effect redraws everything inside it as a softer image.
            shadow = new Border
            {
                Margin = card.Margin, CornerRadius = card.CornerRadius,
                Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = 0.35 }
            };
            var layers = new Grid();
            layers.Children.Add(shadow); layers.Children.Add(card);
            Content = layers;
            KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Escape) Hide(); };
            SizeChanged += delegate { Reposition(); };
            Closing += delegate(object o, System.ComponentModel.CancelEventArgs e) { e.Cancel = !Application.Current.Dispatcher.HasShutdownStarted; Hide(); };
        }

        public void ShowAbove(double centerX, double bottomY)
        {
            Rect area = SystemParameters.WorkArea;
            left = Math.Max(area.Left - Shadow + 8, Math.Min(area.Right - Width + Shadow - 8, centerX - Width / 2));
            bottom = bottomY + Shadow - 8;
            ShowSettings(false);
            Show(); Activate(); Reposition();
            Focus(); // not the link used last time
        }

        void Reposition()
        {
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            Left = Draw.Snap(left, scale); Top = Draw.Snap(bottom - ActualHeight, scale);
        }

        internal void ToggleSettings() { ShowSettings(settingsPanel.Visibility != Visibility.Visible); }

        /// <summary>The settings take the place of the limits: both together are too tall for a small screen.</summary>
        void ShowSettings(bool open)
        {
            settingsPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            accountsPanel.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
            SetText(settingsLink, open ? "Back" : "Settings");
        }

        public void Update(List<AccountView> accounts, string note, Theme t)
        {
            if (theme != t)
            {
                theme = t;
                card.Background = shadow.Background = t.Panel; card.BorderBrush = t.Border; Foreground = t.Ink;
                switchTemplate = null;
                BuildSettings();
            }
            accountsPanel.Children.Clear();
            if (accounts.Count == 0) accountsPanel.Children.Add(Text("Nothing to show. Turn on Claude or Codex in Settings.", 13, theme.Ink2));
            for (int i = 0; i < accounts.Count; i++) AddAccount(accounts[i], i > 0);
            if (note != null) { TextBlock n = Text(note, 12, theme.Ink2); n.Margin = new Thickness(0, 14, 0, 0); accountsPanel.Children.Add(n); }
        }

        void AddAccount(AccountView a, bool divider)
        {
            if (divider) accountsPanel.Children.Add(new Border { Height = 1, Background = theme.Line, Margin = new Thickness(0, 14, 0, 13) });
            var head = new DockPanel();
            TextBlock updated = Text(a.UpdatedUtc == null ? "" : "Updated " + a.UpdatedUtc.Value.ToLocalTime().ToString("HH:mm"), 11.5, theme.Ink2);
            updated.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(updated, Dock.Right);
            head.Children.Add(updated);
            TextBlock name = Text(a.Name, 14, a.IsClaude ? theme.Claude : theme.Codex);
            name.FontWeight = FontWeights.SemiBold;
            head.Children.Add(name);
            accountsPanel.Children.Add(head);
            if (a.Error != null)
            {
                TextBlock e = Text(a.Error, 12, theme.ForLevel(Level.Yellow));
                e.Margin = new Thickness(0, 4, 0, 0);
                accountsPanel.Children.Add(e);
            }
            if (a.UpdatedUtc == null)
            {
                if (a.Error == null) accountsPanel.Children.Add(Text("Loading…", 12, theme.Ink2));
                return;
            }
            AddWindow("5-hour", a.FiveHour, a.Stale);
            AddWindow("Weekly", a.Weekly, a.Stale);
        }

        void AddWindow(string label, Pace p, bool stale)
        {
            var box = new StackPanel { Margin = new Thickness(0, 9, 0, 0), Opacity = stale ? 0.5 : 1 };
            var line = new DockPanel();
            TextBlock reset = Text(p == null ? "not on this plan" : p.Left == null ? "" : "resets in " + Format.Left(p.Left.Value), 12.5, theme.Ink2);
            DockPanel.SetDock(reset, Dock.Right);
            line.Children.Add(reset);
            line.Children.Add(Text(label + "  ", 12.5, theme.Ink));
            if (p != null)
            {
                TextBlock value = Text(Draw.Percent(p, settings) + (settings.ShowLeft ? " left" : ""), 12.5,
                    settings.Colors && p.Level != Level.Green ? theme.ForLevel(p.Level) : theme.Ink);
                value.FontWeight = FontWeights.SemiBold;
                line.Children.Add(value);
            }
            box.Children.Add(line);
            if (p != null)
            {
                box.Children.Add(new BarElement(p, settings, theme) { Margin = new Thickness(0, 4, 0, 3) });
                box.Children.Add(Text(Format.Forecast(p), 12, theme.Ink2));
            }
            accountsPanel.Children.Add(box);
        }

        void BuildSettings()
        {
            settingsPanel.Children.Clear();
            AddHeading("Accounts");
            AddSwitch("Show Claude", settings.ShowClaude, v => settings.ShowClaude = v);
            AddSwitch("Show Codex", settings.ShowCodex, v => settings.ShowCodex = v);
            AddHeading("Display");
            AddSwitch("Show what's left instead of used", settings.ShowLeft, v => settings.ShowLeft = v);
            AddSwitch("Time until reset", settings.ShowTime, v => settings.ShowTime = v);
            AddSwitch("\"Should be here\" mark", settings.ShowMark, v => settings.ShowMark = v);
            AddSwitch("Green, yellow and red", settings.Colors, v => settings.Colors = v);
            AddHeading("Taskbar");
            AddSwitch("Compact layout", settings.Compact, v => settings.Compact = v);
            AddSwitch("Sit next to the clock", settings.ByClock, v => settings.ByClock = v);
            AddHeading("Startup");
            AddSwitch("Start with Windows", getStartup(), setStartup);
        }

        void AddHeading(string name)
        {
            bool first = settingsPanel.Children.Count == 0;
            if (!first) settingsPanel.Children.Add(new Border { Height = 1, Background = theme.Line, Margin = new Thickness(0, 9, 0, 10) });
            TextBlock heading = Text(name, 12, theme.Ink2);
            heading.FontWeight = FontWeights.SemiBold;
            heading.Margin = new Thickness(0, 0, 0, 3);
            settingsPanel.Children.Add(heading);
        }

        void AddSwitch(string label, bool on, Action<bool> set)
        {
            if (switchTemplate == null) switchTemplate = MakeSwitch();
            var sw = new ToggleButton
            {
                IsChecked = on, Template = switchTemplate, FocusVisualStyle = null, Content = Text(label, 13, theme.Ink),
                Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Stretch
            };
            System.Windows.Automation.AutomationProperties.SetName(sw, label);
            sw.Checked += delegate { set(true); changed(); };
            sw.Unchecked += delegate { set(false); changed(); };
            settingsPanel.Children.Add(sw);
        }

        ControlTemplate MakeSwitch()
        {
            string on = theme.ForLevel(Level.Green).ToString(), off = theme.Ink2.ToString(), focus = theme.Ink.ToString();
            return (ControlTemplate)XamlReader.Parse(
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ToggleButton'>" +
                "<DockPanel Background='Transparent' Height='26'>" +
                "<Border x:Name='track' DockPanel.Dock='Right' Width='36' Height='18' CornerRadius='9' BorderThickness='1' BorderBrush='" + off + "' Background='Transparent' VerticalAlignment='Center'>" +
                "<Ellipse x:Name='knob' Width='10' Height='10' Fill='" + off + "' HorizontalAlignment='Left' Margin='3,0'/></Border>" +
                "<ContentPresenter VerticalAlignment='Center'/></DockPanel>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsChecked' Value='True'><Setter TargetName='track' Property='Background' Value='" + on + "'/><Setter TargetName='track' Property='BorderBrush' Value='" + on + "'/>" +
                "<Setter TargetName='knob' Property='HorizontalAlignment' Value='Right'/><Setter TargetName='knob' Property='Fill' Value='White'/></Trigger>" +
                "<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='track' Property='BorderBrush' Value='" + focus + "'/></Trigger>" +
                "</ControlTemplate.Triggers></ControlTemplate>");
        }

        static TextBlock Text(string s, double size, Brush brush)
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = brush, TextWrapping = TextWrapping.Wrap };
        }

        /// <summary>The padding keeps the tail of a g from being cut off at some scalings.</summary>
        static Button Link(string s, Action click)
        {
            var text = new TextBlock { FontSize = 12.5, Padding = new Thickness(0, 0, 0, 2) };
            var b = new Button { Content = text, Cursor = Cursors.Hand, Template = LinkTemplate, FocusVisualStyle = null };
            SetText(b, s);
            b.SetBinding(ForegroundProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Window), 1) });
            // A clicked link keeps the focus; only someone using the keyboard needs to see where it is.
            Action underline = () => text.TextDecorations = b.IsMouseOver || (b.IsKeyboardFocused && InputManager.Current.MostRecentInputDevice is KeyboardDevice)
                ? TextDecorations.Underline : null;
            b.MouseEnter += delegate { underline(); }; b.MouseLeave += delegate { underline(); };
            b.GotKeyboardFocus += delegate { underline(); }; b.LostKeyboardFocus += delegate { underline(); };
            b.Click += delegate { click(); };
            return b;
        }

        static void SetText(Button link, string s)
        {
            ((TextBlock)link.Content).Text = s;
            System.Windows.Automation.AutomationProperties.SetName(link, s);
        }

        static readonly ControlTemplate LinkTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>" +
            "<Border Background='Transparent'><ContentPresenter/></Border></ControlTemplate>");
    }
}
