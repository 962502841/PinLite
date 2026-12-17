using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace PinLite
{
    /// <summary>统一的现代浅色界面风格：圆角白卡、胶囊开关、蓝色主按钮、克制的灰色分隔。</summary>
    internal static class UiTheme
    {
        public static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI, Segoe UI");
        public static readonly SolidColorBrush TextBrush = Frozen(0x11, 0x18, 0x27);
        public static readonly SolidColorBrush SubTextBrush = Frozen(0x8A, 0x94, 0xA6);
        public static readonly SolidColorBrush AccentBrush = Frozen(0x16, 0x77, 0xFF);
        public static readonly SolidColorBrush DangerBrush = Frozen(0xDC, 0x26, 0x26);
        public static readonly SolidColorBrush BorderBrush = Frozen(0xEC, 0xEE, 0xF2);
        public static readonly SolidColorBrush InputBgBrush = Frozen(0xF5, 0xF6, 0xF8);

        public static SolidColorBrush Frozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        // ---------------- 右键菜单（WPF，贴图 / 翻译贴图 / 托盘共用） ----------------

        static readonly ControlTemplate MenuTemplate = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='{x:Type ContextMenu}'>
  <Border Margin='8' MinWidth='184' Background='#FFFFFF' BorderBrush='#ECEEF2' BorderThickness='1'
          CornerRadius='10' Padding='5'>
    <Border.Effect>
      <DropShadowEffect BlurRadius='18' ShadowDepth='4' Direction='270' Opacity='0.18' Color='#0F172A'/>
    </Border.Effect>
    <ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'>
      <ItemsPresenter/>
    </ScrollViewer>
  </Border>
</ControlTemplate>");

        static readonly ControlTemplate MenuActionTemplate = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='{x:Type MenuItem}'>
  <Border x:Name='Bd' Margin='0,1' Padding='9,5' CornerRadius='7' Background='Transparent'>
    <ContentPresenter ContentSource='Header' RecognizesAccessKey='True' VerticalAlignment='Center'/>
  </Border>
  <ControlTemplate.Triggers>
    <Trigger Property='IsHighlighted' Value='True'>
      <Setter TargetName='Bd' Property='Background' Value='#F5F7FA'/>
    </Trigger>
    <MultiTrigger>
      <MultiTrigger.Conditions>
        <Condition Property='IsHighlighted' Value='True'/>
        <Condition Property='Tag' Value='danger'/>
      </MultiTrigger.Conditions>
      <Setter TargetName='Bd' Property='Background' Value='#FEF2F2'/>
    </MultiTrigger>
    <Trigger Property='IsEnabled' Value='False'>
      <Setter Property='Opacity' Value='0.45'/>
    </Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>");

        static readonly ControlTemplate MenuToggleTemplate = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='{x:Type MenuItem}'>
  <Border x:Name='Bd' Margin='0,1' Padding='9,5' CornerRadius='6' Background='Transparent'>
    <Grid>
      <Grid.ColumnDefinitions>
        <ColumnDefinition Width='*'/>
        <ColumnDefinition Width='Auto'/>
      </Grid.ColumnDefinitions>
      <ContentPresenter Grid.Column='0' ContentSource='Header' RecognizesAccessKey='True' VerticalAlignment='Center'/>
      <Border Grid.Column='1' x:Name='Track' Width='30' Height='18' CornerRadius='9' Background='#E5E7EB'
              Margin='12,0,0,0' VerticalAlignment='Center'>
        <Ellipse x:Name='Knob' Width='12' Height='12' Fill='#6B7280' HorizontalAlignment='Left'
                 VerticalAlignment='Center' Margin='3,0,0,0'/>
      </Border>
    </Grid>
  </Border>
  <ControlTemplate.Triggers>
    <Trigger Property='IsChecked' Value='True'>
      <Setter TargetName='Track' Property='Background' Value='#1677FF'/>
      <Setter TargetName='Knob' Property='Fill' Value='#FFFFFF'/>
      <Setter TargetName='Knob' Property='HorizontalAlignment' Value='Right'/>
      <Setter TargetName='Knob' Property='Margin' Value='0,0,3,0'/>
    </Trigger>
    <Trigger Property='IsHighlighted' Value='True'>
      <Setter TargetName='Bd' Property='Background' Value='#F5F7FA'/>
    </Trigger>
    <Trigger Property='IsEnabled' Value='False'>
      <Setter Property='Opacity' Value='0.45'/>
    </Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>");

        static readonly ControlTemplate SeparatorTemplate = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='{x:Type Separator}'>
  <Border Height='1' Margin='8,4,8,4' Background='#EEF0F3' SnapsToDevicePixels='True'/>
</ControlTemplate>");

        static readonly Style MenuActionStyle = BuildMenuActionStyle();
        static readonly Style MenuToggleStyle = BuildMenuToggleStyle();
        static readonly Style SeparatorStyle = BuildSeparatorStyle();

        static Style BuildMenuActionStyle()
        {
            var style = new Style(typeof(MenuItem));
            style.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 13.5));
            style.Setters.Add(new Setter(Control.FontFamilyProperty, UiFont));
            style.Setters.Add(new Setter(Control.TemplateProperty, MenuActionTemplate));
            return style;
        }

        static Style BuildMenuToggleStyle()
        {
            var style = new Style(typeof(MenuItem));
            style.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 13.5));
            style.Setters.Add(new Setter(Control.FontFamilyProperty, UiFont));
            style.Setters.Add(new Setter(Control.TemplateProperty, MenuToggleTemplate));
            return style;
        }

        static Style BuildSeparatorStyle()
        {
            var style = new Style(typeof(Separator));
            style.Setters.Add(new Setter(Control.TemplateProperty, SeparatorTemplate));
            return style;
        }

        static ContextMenu _activeMenu;

        public static ContextMenu CreateContextMenu()
        {
            var menu = new ContextMenu
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                HasDropShadow = false,
                StaysOpen = false,
                Template = MenuTemplate
            };
            menu.Opened += (s, e) =>
            {
                var previous = _activeMenu;
                if (previous != null && !ReferenceEquals(previous, menu))
                {
                    try { previous.IsOpen = false; } catch { }
                }
                _activeMenu = menu;
                MenuDismissHook.Install(menu);
            };
            menu.Closed += (s, e) =>
            {
                MenuDismissHook.Uninstall(menu);
                if (ReferenceEquals(_activeMenu, menu)) _activeMenu = null;
            };
            return menu;
        }

        public static MenuItem AddItem(ContextMenu menu, string title, Action action, bool danger = false)
        {
            var item = new MenuItem
            {
                Header = title,
                Style = MenuActionStyle
            };
            if (danger)
            {
                item.Foreground = DangerBrush;
                item.Tag = "danger";
            }
            item.Click += (s, e) => action?.Invoke();
            menu.Items.Add(item);
            return item;
        }

        public static MenuItem AddToggle(ContextMenu menu, string title, Func<bool> get, Action<bool> set)
        {
            bool current = false;
            try { current = get != null && get(); } catch { }
            var item = new MenuItem
            {
                Header = title,
                Style = MenuToggleStyle,
                IsChecked = current
            };
            item.Click += (s, e) =>
            {
                bool next = !current;
                try { set?.Invoke(next); } catch { }
                bool fresh = current;
                try { fresh = get != null && get(); } catch { }
                current = fresh;
                item.IsChecked = fresh;
            };
            menu.Items.Add(item);
            return item;
        }

        public static void AddSeparator(ContextMenu menu)
        {
            menu.Items.Add(new Separator { Style = SeparatorStyle });
        }

        // ---------------- 设置界面控件 ----------------

        static readonly ControlTemplate SwitchTemplate = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='{x:Type CheckBox}'>
  <Grid Width='44' Height='24' Background='Transparent'>
    <Border x:Name='Track' CornerRadius='12' Background='#E5E7EB'/>
    <Ellipse x:Name='Knob' Width='16' Height='16' Fill='#6B7280' HorizontalAlignment='Left'
             VerticalAlignment='Center' Margin='4,0,0,0'/>
  </Grid>
  <ControlTemplate.Triggers>
    <Trigger Property='IsChecked' Value='True'>
      <Setter TargetName='Track' Property='Background' Value='#1677FF'/>
      <Setter TargetName='Knob' Property='Fill' Value='#FFFFFF'/>
      <Setter TargetName='Knob' Property='HorizontalAlignment' Value='Right'/>
      <Setter TargetName='Knob' Property='Margin' Value='0,0,4,0'/>
    </Trigger>
    <Trigger Property='IsEnabled' Value='False'>
      <Setter Property='Opacity' Value='0.45'/>
    </Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>");

        static readonly Style SwitchStyle = BuildSwitchStyle();

        static Style BuildSwitchStyle()
        {
            var style = new Style(typeof(CheckBox));
            style.Setters.Add(new Setter(Control.TemplateProperty, SwitchTemplate));
            style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 44.0));
            style.Setters.Add(new Setter(FrameworkElement.HeightProperty, 24.0));
            style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            style.Setters.Add(new Setter(UIElement.FocusableProperty, false));
            style.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
            return style;
        }

        public static CheckBox CreateSwitch(bool isChecked)
        {
            return new CheckBox { Style = SwitchStyle, IsChecked = isChecked };
        }

        static readonly ControlTemplate InputTemplate = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='{x:Type TextBox}'>
  <Border x:Name='Bd' Background='#F5F6F8' BorderBrush='#E7EAF0' BorderThickness='1' CornerRadius='9'
          Padding='{TemplateBinding Padding}'>
    <ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='Center' VerticalScrollBarVisibility='Hidden'
                  HorizontalScrollBarVisibility='Hidden'/>
  </Border>
  <ControlTemplate.Triggers>
    <Trigger Property='IsKeyboardFocused' Value='True'>
      <Setter TargetName='Bd' Property='Background' Value='#FFFFFF'/>
      <Setter TargetName='Bd' Property='BorderBrush' Value='#1677FF'/>
    </Trigger>
    <Trigger Property='IsEnabled' Value='False'>
      <Setter TargetName='Bd' Property='Opacity' Value='0.45'/>
    </Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>");

        static readonly Style InputStyle = BuildInputStyle();

        static Style BuildInputStyle()
        {
            var style = new Style(typeof(TextBox));
            style.Setters.Add(new Setter(Control.TemplateProperty, InputTemplate));
            style.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 13.5));
            style.Setters.Add(new Setter(Control.FontFamilyProperty, UiFont));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 0, 10, 0)));
            style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            style.Setters.Add(new Setter(TextBox.CaretBrushProperty, AccentBrush));
            style.Setters.Add(new Setter(TextBox.SelectionBrushProperty, Frozen(0xBF, 0xDB, 0xFF)));
            return style;
        }

        public static Style TextInputStyle => InputStyle;

        static readonly ControlTemplate ComboItemTemplate = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='{x:Type ComboBoxItem}'>
  <Border x:Name='Bd' Margin='0,1' Padding='10,8' CornerRadius='7' Background='Transparent'>
    <ContentPresenter/>
  </Border>
  <ControlTemplate.Triggers>
    <Trigger Property='IsHighlighted' Value='True'>
      <Setter TargetName='Bd' Property='Background' Value='#F5F7FA'/>
    </Trigger>
    <Trigger Property='IsSelected' Value='True'>
      <Setter TargetName='Bd' Property='Background' Value='#EAF4FF'/>
    </Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>");

        static readonly ControlTemplate ComboTemplate = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='{x:Type ComboBox}'>
  <Grid>
    <ToggleButton x:Name='DropBtn' Focusable='False' ClickMode='Press'
                  IsChecked='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'>
      <ToggleButton.Template>
        <ControlTemplate TargetType='{x:Type ToggleButton}'>
          <Border x:Name='Bd' Background='#F5F6F8' BorderBrush='#E7EAF0' BorderThickness='1' CornerRadius='9'>
            <Path Data='M 0 0 L 4.5 4.5 L 9 0' Stroke='#6B7280' StrokeThickness='1.6'
                  HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,13,0'
                  StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='Bd' Property='BorderBrush' Value='#CBD5E1'/>
            </Trigger>
            <Trigger Property='IsChecked' Value='True'>
              <Setter TargetName='Bd' Property='BorderBrush' Value='#1677FF'/>
              <Setter TargetName='Bd' Property='Background' Value='#FFFFFF'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </ToggleButton.Template>
    </ToggleButton>
    <ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}'
                      ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'
                      Margin='12,0,34,0' VerticalAlignment='Center' HorizontalAlignment='Left'/>
    <Popup x:Name='Popup' Placement='Bottom' VerticalOffset='4' IsOpen='{TemplateBinding IsDropDownOpen}'
           AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'>
      <Border MinWidth='220' MaxHeight='280' Background='#FFFFFF' BorderBrush='#E7EAF0' BorderThickness='1'
              CornerRadius='10' Padding='5'>
        <Border.Effect>
          <DropShadowEffect BlurRadius='18' ShadowDepth='4' Opacity='0.16' Color='#0F172A'/>
        </Border.Effect>
        <ScrollViewer VerticalScrollBarVisibility='Auto'>
          <ItemsPresenter/>
        </ScrollViewer>
      </Border>
    </Popup>
  </Grid>
</ControlTemplate>");

        static readonly Style ComboItemStyle = BuildComboItemStyle();
        static readonly Style ComboStyle = BuildComboStyle();

        static Style BuildComboItemStyle()
        {
            var style = new Style(typeof(ComboBoxItem));
            style.Setters.Add(new Setter(Control.TemplateProperty, ComboItemTemplate));
            style.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 13.5));
            style.Setters.Add(new Setter(Control.FontFamilyProperty, UiFont));
            style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            var selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Control.ForegroundProperty, AccentBrush));
            style.Triggers.Add(selected);
            return style;
        }

        static Style BuildComboStyle()
        {
            var style = new Style(typeof(ComboBox));
            style.Setters.Add(new Setter(Control.TemplateProperty, ComboTemplate));
            style.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 13.5));
            style.Setters.Add(new Setter(Control.FontFamilyProperty, UiFont));
            style.Setters.Add(new Setter(FrameworkElement.HeightProperty, 38.0));
            style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            style.Setters.Add(new Setter(ItemsControl.ItemContainerStyleProperty, ComboItemStyle));
            return style;
        }

        public static ComboBox CreateComboBox()
        {
            return new ComboBox { Style = ComboStyle };
        }

        static readonly ControlTemplate ButtonTemplate = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='{x:Type Button}'>
  <Border x:Name='Bd' Background='{TemplateBinding Background}' CornerRadius='9'
          Padding='{TemplateBinding Padding}'>
    <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='True'/>
  </Border>
</ControlTemplate>");

        static readonly Style PrimaryButtonStyle = BuildButtonStyle(true);
        static readonly Style SecondaryButtonStyle = BuildButtonStyle(false);

        static Style BuildButtonStyle(bool primary)
        {
            var style = new Style(typeof(Button));
            var bg = primary ? AccentBrush : Frozen(0xF3, 0xF4, 0xF6);
            var hover = primary ? Frozen(0x0F, 0x6A, 0xE8) : Frozen(0xE9, 0xEC, 0xF1);
            var pressed = primary ? Frozen(0x0C, 0x5A, 0xC8) : Frozen(0xDF, 0xE3, 0xEA);
            style.Setters.Add(new Setter(Control.BackgroundProperty, bg));
            style.Setters.Add(new Setter(Control.ForegroundProperty, primary ? Brushes.White : TextBrush));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 13.5));
            style.Setters.Add(new Setter(Control.FontFamilyProperty, UiFont));
            style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(18, 0, 18, 0)));
            style.Setters.Add(new Setter(FrameworkElement.HeightProperty, 38.0));
            style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            style.Setters.Add(new Setter(Control.TemplateProperty, ButtonTemplate));
            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Control.BackgroundProperty, hover));
            style.Triggers.Add(hoverTrigger);
            var pressedTrigger = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressedTrigger.Setters.Add(new Setter(Control.BackgroundProperty, pressed));
            style.Triggers.Add(pressedTrigger);
            var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45));
            style.Triggers.Add(disabledTrigger);
            return style;
        }

        public static Button CreateButton(string text, bool primary)
        {
            return new Button
            {
                Content = text,
                Style = primary ? PrimaryButtonStyle : SecondaryButtonStyle
            };
        }

        static readonly ControlTemplate ScrollBarTemplate = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='{x:Type ScrollBar}'>
  <Grid Background='Transparent' Width='8'>
    <Track x:Name='PART_Track' IsDirectionReversed='True'>
      <Track.DecreaseRepeatButton>
        <RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/>
      </Track.DecreaseRepeatButton>
      <Track.Thumb>
        <Thumb>
          <Thumb.Template>
            <ControlTemplate TargetType='{x:Type Thumb}'>
              <Border Background='#D6DBE3' CornerRadius='4' Margin='1,0'/>
            </ControlTemplate>
          </Thumb.Template>
        </Thumb>
      </Track.Thumb>
      <Track.IncreaseRepeatButton>
        <RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/>
      </Track.IncreaseRepeatButton>
    </Track>
  </Grid>
</ControlTemplate>");

        static readonly Style ScrollBarStyle = BuildScrollBarStyle();

        static Style BuildScrollBarStyle()
        {
            var style = new Style(typeof(ScrollBar));
            style.Setters.Add(new Setter(Control.TemplateProperty, ScrollBarTemplate));
            style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 8.0));
            style.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 8.0));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            return style;
        }

        public static Style SlimScrollBarStyle => ScrollBarStyle;
    }
}