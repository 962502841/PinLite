using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace PinLite
{
    public class SettingsWindow : Window
    {
        HotkeyBox _shotKey, _transKey;
        CheckBox _copy, _startup, _cleanup, _zoomAround, _shadowEnabled;
        ComboBox _provider, _maxZoom, _zoomStep, _opacityWheelMod, _opacityResetMod;
        ComboBox _rotateWheelMod, _rotateResetMod, _mirrorWheelMod, _mirrorResetMod, _ocrProvider;
        TextBox _key, _appid, _region, _target, _zoomStepCustom;
        TextBox _opacityStep, _rotateStep, _shadowColor, _ocrKey, _ocrBaiduKey, _ocrBaiduSecret;
        Border _shadowSwatch;
        Slider _shadowRange;
        TextBlock _shadowRangeValue;

        static readonly ControlTemplate CloseButtonTemplate = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='{x:Type Button}'>
  <Border x:Name='Bd' Background='Transparent' CornerRadius='17'>
    <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
  </Border>
  <ControlTemplate.Triggers>
    <Trigger Property='IsMouseOver' Value='True'>
      <Setter TargetName='Bd' Property='Background' Value='#F1F3F6'/>
    </Trigger>
    <Trigger Property='IsPressed' Value='True'>
      <Setter TargetName='Bd' Property='Background' Value='#E7EAF0'/>
    </Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>");

        public SettingsWindow()
        {
            Title = "PinLite 设置";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            Width = 880;
            Height = Math.Max(580, Math.Min(780, SystemParameters.WorkArea.Height - 40));
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            FontFamily = UiTheme.UiFont;
            FontSize = 13.5;
            UseLayoutRounding = true;
            Resources.Add(typeof(ScrollBar), UiTheme.SlimScrollBarStyle);

            var cfg = App.Cfg;

            // 外层留出透明边距给窗口阴影
            var outer = new Grid { Margin = new Thickness(26) };
            var card = new Border
            {
                Background = UiTheme.Frozen(0xF6, 0xF7, 0xF9),
                CornerRadius = new CornerRadius(18),
                BorderBrush = UiTheme.Frozen(0xE8, 0xEB, 0xF0),
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 34,
                    ShadowDepth = 8,
                    Direction = 270,
                    Opacity = 0.22,
                    Color = Color.FromRgb(0x0F, 0x17, 0x2A)
                }
            };
            outer.Children.Add(card);

            var layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            card.Child = layout;

            // ---- 顶部标题栏 ----
            var header = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(18, 18, 0, 0),
                Padding = new Thickness(28, 20, 20, 18)
            };
            var headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titles.Children.Add(new TextBlock
            {
                Text = "设置中心",
                FontSize = 21,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.TextBrush
            });
            titles.Children.Add(new TextBlock
            {
                Text = "PinLite · 截图、贴图与翻译",
                FontSize = 12,
                Foreground = UiTheme.SubTextBrush,
                Margin = new Thickness(0, 4, 0, 0)
            });
            headerGrid.Children.Add(titles);
            var close = new Button
            {
                Content = "✕",
                Width = 34,
                Height = 34,
                FontSize = 13,
                Foreground = UiTheme.SubTextBrush,
                Background = Brushes.Transparent,
                Template = CloseButtonTemplate,
                Cursor = Cursors.Hand,
                Focusable = false,
                VerticalAlignment = VerticalAlignment.Top
            };
            close.Click += (s, e) => Close();
            Grid.SetColumn(close, 1);
            headerGrid.Children.Add(close);
            header.Child = headerGrid;
            header.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.Left) { try { DragMove(); } catch { } }
            };
            Grid.SetRow(header, 0);
            layout.Children.Add(header);

            // ---- 左侧导航 + 右侧分页内容 ----
            var contentGrid = new Grid();
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(176) });
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var sidebar = new Border
            {
                Background = Brushes.White,
                BorderBrush = UiTheme.Frozen(0xEE, 0xF0, 0xF3),
                BorderThickness = new Thickness(0, 1, 1, 0),
                Padding = new Thickness(12, 14, 12, 14)
            };
            var navStack = new StackPanel();
            navStack.Children.Add(new TextBlock
            {
                Text = "设置分类",
                FontSize = 11.5,
                Foreground = UiTheme.SubTextBrush,
                Margin = new Thickness(10, 2, 0, 10)
            });
            sidebar.Child = navStack;
            Grid.SetColumn(sidebar, 0);
            contentGrid.Children.Add(sidebar);

            var pageHost = new Grid { Background = UiTheme.Frozen(0xF6, 0xF7, 0xF9) };
            Grid.SetColumn(pageHost, 1);
            contentGrid.Children.Add(pageHost);

            // ---- 常规 ----
            var pageGeneral = NewPage("常规", "启动行为、剪贴板与临时文件");
            _startup = UiTheme.CreateSwitch(cfg.RunAtStartup);
            _copy = UiTheme.CreateSwitch(cfg.CopyToClipboard);
            _cleanup = UiTheme.CreateSwitch(cfg.CleanupTempPng);
            var generalCard = new StackPanel();
            AddCardRow(generalCard, ToggleRow("开机启动", "仅当前 Windows 用户，登录后自动运行", _startup), true);
            AddCardRow(generalCard, ToggleRow("自动复制到剪贴板", "框选完成后自动把图像复制到系统剪贴板", _copy));
            AddCardRow(generalCard, ToggleRow("清理旧临时图片", "导出时清理临时目录中超过 24 小时的 PNG（关闭则不清理）", _cleanup));
            pageGeneral.Children.Add(SectionCard(generalCard));
            var scrollGeneral = WrapPage(pageGeneral);

            // ---- 快捷键 ----
            var pageKeys = NewPage("快捷键", "全局截图与翻译的触发组合键");
            _shotKey = MakeHotkey(cfg.Hotkey);
            _transKey = MakeHotkey(cfg.TranslateHotkey);
            var keysCard = new StackPanel();
            AddCardRow(keysCard, ControlRow("截图贴图", "按下组合键后拖动框选", _shotKey), true);
            AddCardRow(keysCard, ControlRow("截图翻译", "框选后原位显示中文译文", _transKey));
            pageKeys.Children.Add(SectionCard(keysCard));
            var scrollKeys = WrapPage(pageKeys);

            // ---- 贴图与缩放 ----
            var pageZoom = NewPage("贴图与缩放", "缩放中心、倍率上限与滚轮步进");
            _zoomAround = UiTheme.CreateSwitch(cfg.ZoomAroundCursor);
            var zoomCard = new StackPanel();

            int[] maxZoomChoices = { 200, 400, 800, 1250, 1600, 2000, 3000, 4000, 6000, 8000 };
            int currentMaxZoom = AppConfig.NormalizeMaxZoom(cfg.MaxZoomPercent);
            _maxZoom = UiTheme.CreateComboBox();
            _maxZoom.Width = 190;
            for (int i = 0; i < maxZoomChoices.Length; i++)
            {
                int z = maxZoomChoices[i];
                _maxZoom.Items.Add(new ComboBoxItem
                {
                    Content = z == 2000 ? "2000%（默认）" : z + "%",
                    Tag = z
                });
                if (z == currentMaxZoom) _maxZoom.SelectedIndex = i;
            }
            if (_maxZoom.SelectedIndex < 0) _maxZoom.SelectedIndex = 5;

            _zoomStep = UiTheme.CreateComboBox();
            _zoomStep.Width = 236;
            _zoomStep.ItemsSource = new[] { "固定档位（默认）", "每格 ±5%", "每格 ±10%", "自定义百分比" };
            int currentStep = AppConfig.NormalizeWheelZoomStep(cfg.WheelZoomStepPercent);
            _zoomStep.SelectedIndex = currentStep == 0 ? 0 : currentStep == 5 ? 1 : currentStep == 10 ? 2 : 3;

            _zoomStepCustom = new TextBox
            {
                Style = UiTheme.TextInputStyle,
                Width = 86,
                Height = 38,
                Padding = new Thickness(8, 0, 8, 0),
                TextAlignment = TextAlignment.Center,
                Text = (currentStep > 0 ? currentStep : 10).ToString()
            };
            var customPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            customPanel.Children.Add(_zoomStepCustom);
            customPanel.Children.Add(new TextBlock
            {
                Text = "%",
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = UiTheme.SubTextBrush,
                FontSize = 13
            });
            customPanel.IsEnabled = _zoomStep.SelectedIndex == 3;
            _zoomStep.SelectionChanged += (s, e) => customPanel.IsEnabled = _zoomStep.SelectedIndex == 3;

            AddCardRow(zoomCard, ToggleRow("跟随鼠标缩放", "开启后以鼠标指向的位置为缩放中心；关闭为原位缩放（左上角固定）", _zoomAround), true);
            AddCardRow(zoomCard, ControlRow("最大缩放倍率", "允许放大到的最高上限", _maxZoom));
            AddCardRow(zoomCard, ControlRow("滚轮每格步进", "固定档位，或每次增减 5% / 10% / 自定义", _zoomStep));
            AddCardRow(zoomCard, ControlRow("自定义步进", "范围 1–100，仅在上方选择“自定义百分比”时生效", customPanel));
            pageZoom.Children.Add(SectionCard(zoomCard));
            var scrollZoom = WrapPage(pageZoom);

            // ---- 贴图阴影 ----
            var pageShadow = NewPage("贴图阴影", "贴图外沿蓝光的高度、颜色与范围");
            _shadowEnabled = UiTheme.CreateSwitch(cfg.ShadowEnabled);
            _shadowColor = new TextBox
            {
                Style = UiTheme.TextInputStyle,
                Width = 96,
                Height = 36,
                Padding = new Thickness(8, 0, 8, 0),
                TextAlignment = TextAlignment.Center,
                Text = AppConfig.NormalizeShadowColor(cfg.ShadowColor)
            };
            _shadowSwatch = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(8),
                BorderBrush = UiTheme.Frozen(0xD9, 0xDE, 0xE7),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(PinView.ParseShadowColor(_shadowColor.Text, Color.FromRgb(0x20, 0x96, 0xFF))),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            var pickColor = UiTheme.CreateButton("选择颜色", false);
            pickColor.Width = 88;
            pickColor.Height = 36;
            pickColor.Click += (s, e) =>
            {
                var cd = new System.Windows.Forms.ColorDialog
                {
                    FullOpen = true,
                    Color = ToDrawingColor(PinView.ParseShadowColor(_shadowColor.Text, Color.FromRgb(0x20, 0x96, 0xFF)))
                };
                if (cd.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    _shadowColor.Text = $"#{cd.Color.R:X2}{cd.Color.G:X2}{cd.Color.B:X2}";
            };
            var colorPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            colorPanel.Children.Add(_shadowSwatch);
            colorPanel.Children.Add(_shadowColor);
            colorPanel.Children.Add(pickColor);
            _shadowColor.TextChanged += (s, e) => UpdateShadowSwatch();
            _shadowColor.LostFocus += (s, e) =>
            {
                if (AppConfig.TryNormalizeShadowColor(_shadowColor.Text, out string hex))
                    _shadowColor.Text = hex;
            };

            _shadowRange = new Slider
            {
                Width = 138,
                Minimum = 1,
                Maximum = 40,
                TickFrequency = 1,
                IsSnapToTickEnabled = true,
                VerticalAlignment = VerticalAlignment.Center,
                Value = AppConfig.NormalizeShadowRange(cfg.ShadowRange)
            };
            _shadowRangeValue = new TextBlock
            {
                Width = 36,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = UiTheme.TextBrush,
                FontSize = 13
            };
            _shadowRange.ValueChanged += (s, e) => _shadowRangeValue.Text = ((int)Math.Round(_shadowRange.Value)).ToString();
            _shadowRangeValue.Text = ((int)Math.Round(_shadowRange.Value)).ToString();
            var rangePanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            rangePanel.Children.Add(_shadowRange);
            rangePanel.Children.Add(_shadowRangeValue);

            var shadowCard = new StackPanel();
            AddCardRow(shadowCard, ToggleRow("显示贴图阴影", "关闭后只显示贴图本体，不显示外沿发光阴影", _shadowEnabled), true);
            AddCardRow(shadowCard, ControlRow("阴影颜色", "#RRGGBB，可输入或点击“选择颜色”", colorPanel));
            AddCardRow(shadowCard, ControlRow("阴影范围", "1–40，数值越大外沿扩散越宽", rangePanel));
            pageShadow.Children.Add(SectionCard(shadowCard));
            var scrollShadow = WrapPage(pageShadow);

            // ---- 鼠标手势 ----
            var pageGesture = NewPage("鼠标手势", "滚轮操作与中键复原");
            pageGesture.Children.Add(SectionTitle("滚轮操作", 0));
            _opacityWheelMod = MakeModifierCombo(cfg.OpacityWheelModifier, "Ctrl");
            _rotateWheelMod = MakeModifierCombo(cfg.RotationWheelModifier, "Shift");
            _mirrorWheelMod = MakeModifierCombo(cfg.MirrorWheelModifier, "Alt");
            _opacityResetMod = MakeModifierCombo(cfg.OpacityResetModifier, "Ctrl");
            _rotateResetMod = MakeModifierCombo(cfg.RotationResetModifier, "Shift");
            _mirrorResetMod = MakeModifierCombo(cfg.MirrorResetModifier, "Alt");
            _opacityStep = MakeNumberInput(AppConfig.NormalizeOpacityStep(cfg.OpacityStepPercent).ToString());
            _rotateStep = MakeNumberInput(AppConfig.NormalizeRotationStep(cfg.RotationStepDegrees).ToString());
            var opacityStepPanel = WithUnit(_opacityStep, "%");
            var rotateStepPanel = WithUnit(_rotateStep, "°");

            var wheelCard = new StackPanel();
            AddCardRow(wheelCard, ControlRow("不透明度 · 修饰键 + 滚轮", "按住右侧修饰键滚动滚轮：向上更不透明，向下更透明", WithGestureSuffix(_opacityWheelMod, "+ 滚轮")), true);
            AddCardRow(wheelCard, ControlRow("不透明度 · 每次步进", "范围 1–50，默认 10（每格 ±10%）", opacityStepPanel));
            AddCardRow(wheelCard, ControlRow("旋转 · 修饰键 + 滚轮", "按住右侧修饰键滚动滚轮：向上顺时针，向下逆时针", WithGestureSuffix(_rotateWheelMod, "+ 滚轮")));
            AddCardRow(wheelCard, ControlRow("旋转 · 每次角度", "范围 1–90 度，默认 15 度", rotateStepPanel));
            AddCardRow(wheelCard, ControlRow("镜像 · 修饰键 + 滚轮", "向上滚 = 水平镜像，向下滚 = 垂直镜像", WithGestureSuffix(_mirrorWheelMod, "+ 滚轮")));
            pageGesture.Children.Add(SectionCard(wheelCard));

            pageGesture.Children.Add(SectionTitle("中键复原", 14));

            pageGesture.Children.Add(new Border
            {
                Background = UiTheme.Frozen(0xEF, 0xF6, 0xFF),
                BorderBrush = UiTheme.Frozen(0xD8, 0xE8, 0xFF),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 10),
                Child = new StackPanel
                {
                    Children =
                    {
                        new TextBlock
                        {
                            Text = "按住修饰键 + 单击鼠标中键",
                            FontSize = 13,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = UiTheme.Frozen(0x0B, 0x57, 0xD0)
                        },
                        new TextBlock
                        {
                            Text = "中键和滚轮是两个不同按键，因此这里的修饰键可以和上面的滚轮修饰键相同，不会冲突。",
                            FontSize = 12,
                            Foreground = UiTheme.SubTextBrush,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 3, 0, 0)
                        }
                    }
                }
            });

            var resetCard = new StackPanel();
            AddCardRow(resetCard, ControlRow("恢复 100% 不透明度", "按住右侧修饰键并单击中键，不透明度立即恢复为 100%", WithGestureSuffix(_opacityResetMod, "+ 中键")), true);
            AddCardRow(resetCard, ControlRow("旋转复位", "按住右侧修饰键并单击中键，旋转角度立即归零", WithGestureSuffix(_rotateResetMod, "+ 中键")));
            AddCardRow(resetCard, ControlRow("镜像复位（水平 + 垂直）", "按住右侧修饰键并单击中键，同时取消水平与垂直镜像", WithGestureSuffix(_mirrorResetMod, "+ 中键")));
            pageGesture.Children.Add(SectionCard(resetCard));

            pageGesture.Children.Add(new TextBlock
            {
                Text = $"滚轮操作：直接滚轮缩放 · {cfg.OpacityWheelModifier}+滚轮不透明度（±{AppConfig.NormalizeOpacityStep(cfg.OpacityStepPercent)}%）· {cfg.RotationWheelModifier}+滚轮旋转（±{AppConfig.NormalizeRotationStep(cfg.RotationStepDegrees)}°）· {cfg.MirrorWheelModifier}+滚轮镜像\n"
                     + $"中键复原：{cfg.OpacityResetModifier}+中键恢复 100% · {cfg.RotationResetModifier}+中键旋转复位 · {cfg.MirrorResetModifier}+中键镜像复位（与滚轮是不同按键，互不冲突）· H / V 镜像 · 右键打开贴图菜单",
                Foreground = UiTheme.SubTextBrush,
                FontSize = 12,
                LineHeight = 20,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(6, 14, 6, 0)
            });
            var scrollGesture = WrapPage(pageGesture);

            // ---- 翻译后端 ----
            var pageTranslate = NewPage("翻译后端", "文字识别（OCR）与翻译服务配置");
            _provider = UiTheme.CreateComboBox();
            _provider.Width = 236;
            _provider.ItemsSource = new[] { "必应（免费，无需注册）", "百度（需 AppId + 密钥）", "Azure（需 Key + 区域）", "关闭翻译" };
            string p = (cfg.Translate.Provider ?? "bing").ToLowerInvariant();
            _provider.SelectedIndex = p == "baidu" ? 1 : p == "azure" || p == "microsoft" ? 2 : p == "none" ? 3 : 0;

            _ocrProvider = UiTheme.CreateComboBox();
            _ocrProvider.Width = 236;
            _ocrProvider.ItemsSource = new[]
            {
                "自动（百度优先 + OCR.space）",
                "仅本机 OCR（仅中/英，离线）",
                "仅 OCR.space（海外云端）",
                "仅百度 OCR（国内，需密钥）"
            };
            string op = (cfg.Translate.OcrProvider ?? "auto").Trim().ToLowerInvariant();
            _ocrProvider.SelectedIndex = op == "local" ? 1 : op == "ocrspace" ? 2 : op == "baidu" ? 3 : 0;
            _ocrKey = MakeInput(cfg.Translate.OcrSpaceKey);
            _ocrBaiduKey = MakeInput(cfg.Translate.OcrBaiduApiKey);
            _ocrBaiduSecret = MakeInput(cfg.Translate.OcrBaiduSecretKey);

            _key = MakeInput(cfg.Translate.Key);
            _appid = MakeInput(cfg.Translate.AppId);
            _region = MakeInput(cfg.Translate.Region);
            _target = MakeInput(cfg.Translate.Target);

            var translateCard = new StackPanel();
            AddCardRow(translateCard, ControlRow("文字识别（OCR）", "支持日/韩/俄/阿拉伯等主流文字。自动模式：已填百度 OCR 密钥时优先国内百度，否则用 OCR.space，失败回退本机 OCR", _ocrProvider), true);
            AddCardRow(translateCard, FieldRow("OCR.space 密钥（可选）", "留空使用公共测试 key；如遇限流可在 ocr.space 免费申请个人 key 填入", _ocrKey));
            AddCardRow(translateCard, FieldRow("百度 OCR API Key（可选）", "百度智能云 → 文字识别 → 创建应用获取；填写后自动模式会优先使用国内百度 OCR", _ocrBaiduKey));
            AddCardRow(translateCard, FieldRow("百度 OCR Secret Key（可选）", "与 API Key 配套；留空则不启用百度 OCR", _ocrBaiduSecret));
            AddCardRow(translateCard, ControlRow("翻译服务", "默认使用免费必应", _provider));
            AddCardRow(translateCard, FieldRow("密钥（Key）", "Azure 密钥或百度密钥；留空使用免费必应", _key));
            AddCardRow(translateCard, FieldRow("AppId", "仅百度翻译需要", _appid));
            AddCardRow(translateCard, FieldRow("Region", "仅 Azure 需要，例如 eastasia", _region));
            AddCardRow(translateCard, FieldRow("目标语言", "留空译为简体中文；也可填 en / ja / ko / fr / de / es / ru 等。同一界面出现多国语言时会逐行一起翻译", _target));
            pageTranslate.Children.Add(SectionCard(translateCard));
            var scrollTranslate = WrapPage(pageTranslate);

            var pages = new List<FrameworkElement> { scrollGeneral, scrollKeys, scrollZoom, scrollShadow, scrollGesture, scrollTranslate };
            foreach (var page in pages)
            {
                page.Visibility = Visibility.Collapsed;
                pageHost.Children.Add(page);
            }

            // ---- 左侧列表项 ----
            string[] navTitles = { "常规", "快捷键", "贴图与缩放", "贴图阴影", "鼠标手势", "翻译后端" };
            var navEntries = new List<(Border Container, TextBlock Label, Border Accent)>();

            Action<int> selectPage = null;
            selectPage = index =>
            {
                for (int i = 0; i < pages.Count; i++)
                {
                    bool active = i == index;
                    pages[i].Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                    var entry = navEntries[i];
                    entry.Container.Background = active ? UiTheme.Frozen(0xEA, 0xF4, 0xFF) : Brushes.Transparent;
                    entry.Label.Foreground = active ? UiTheme.AccentBrush : UiTheme.TextBrush;
                    entry.Label.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                    entry.Accent.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                }
            };

            for (int i = 0; i < navTitles.Length; i++)
            {
                int pageIndex = i;
                var accent = new Border
                {
                    Width = 3,
                    Height = 16,
                    CornerRadius = new CornerRadius(2),
                    Background = UiTheme.AccentBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Visibility = Visibility.Collapsed
                };
                var label = new TextBlock
                {
                    Text = navTitles[i],
                    FontSize = 13.5,
                    Foreground = UiTheme.TextBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(10, 0, 0, 0)
                };
                var rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.Children.Add(accent);
                Grid.SetColumn(label, 1);
                rowGrid.Children.Add(label);
                var item = new Border
                {
                    Height = 40,
                    CornerRadius = new CornerRadius(10),
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand,
                    Margin = new Thickness(0, 0, 0, 4),
                    Padding = new Thickness(8, 0, 8, 0),
                    Child = rowGrid
                };
                item.MouseLeftButtonDown += (s, e) => selectPage(pageIndex);
                item.MouseEnter += (s, e) =>
                {
                    if (pages[pageIndex].Visibility != Visibility.Visible)
                        item.Background = UiTheme.Frozen(0xF5, 0xF7, 0xFA);
                };
                item.MouseLeave += (s, e) =>
                {
                    if (pages[pageIndex].Visibility != Visibility.Visible)
                        item.Background = Brushes.Transparent;
                };
                navEntries.Add((item, label, accent));
                navStack.Children.Add(item);
            }

            selectPage(0);

            Grid.SetRow(contentGrid, 1);
            layout.Children.Add(contentGrid);

            // ---- 底部操作栏 ----
            var footer = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(26, 15, 26, 17)
            };
            var footerGrid = new Grid();
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footerGrid.Children.Add(new TextBlock
            {
                Text = "修改后点击保存生效",
                Foreground = UiTheme.SubTextBrush,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            });
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            var cancel = UiTheme.CreateButton("取消", false);
            cancel.Width = 92;
            cancel.IsCancel = true;
            cancel.Click += (s, e) => Close();
            var save = UiTheme.CreateButton("保存", true);
            save.Width = 92;
            save.IsDefault = true;
            save.Margin = new Thickness(10, 0, 0, 0);
            save.Click += OnSave;
            btns.Children.Add(cancel);
            btns.Children.Add(save);
            Grid.SetColumn(btns, 1);
            footerGrid.Children.Add(btns);
            footer.Child = footerGrid;
            Grid.SetRow(footer, 2);
            layout.Children.Add(footer);

            Content = outer;
            Loaded += (s, e) => { Activate(); };
        }

        static StackPanel NewPage(string title, string subtitle)
        {
            var page = new StackPanel { Margin = new Thickness(24, 20, 22, 22) };
            page.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 19,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.TextBrush
            });
            page.Children.Add(new TextBlock
            {
                Text = subtitle,
                FontSize = 12.5,
                Foreground = UiTheme.SubTextBrush,
                Margin = new Thickness(0, 4, 0, 16)
            });
            return page;
        }

        static ScrollViewer WrapPage(UIElement page) => new ScrollViewer
        {
            Content = page,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
            Padding = new Thickness(0, 0, 4, 0)
        };

        static TextBlock SectionTitle(string text, double top = 14) => new TextBlock
        {
            Text = text,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = UiTheme.SubTextBrush,
            Margin = new Thickness(4, top, 0, 7)
        };

        static Border SectionCard(UIElement child) => new Border
        {
            Background = Brushes.White,
            CornerRadius = new CornerRadius(14),
            BorderBrush = UiTheme.Frozen(0xEE, 0xF0, 0xF3),
            BorderThickness = new Thickness(1),
            Child = child
        };

        static void AddCardRow(StackPanel card, UIElement row, bool first = false)
        {
            if (!first)
            {
                card.Children.Add(new Border
                {
                    Height = 1,
                    Background = UiTheme.Frozen(0xF0, 0xF2, 0xF5),
                    Margin = new Thickness(18, 0, 18, 0)
                });
            }
            card.Children.Add(row);
        }

        static Grid ToggleRow(string title, string subtitle, CheckBox toggle)
        {
            var grid = BaseRow();
            var left = LabelStack(title, subtitle, 16);
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);
            toggle.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(toggle, 1);
            grid.Children.Add(toggle);
            return grid;
        }

        static Grid ControlRow(string title, string subtitle, FrameworkElement control)
        {
            var grid = BaseRow();
            var left = LabelStack(title, subtitle, 16);
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);
            control.VerticalAlignment = VerticalAlignment.Center;
            control.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(control, 1);
            grid.Children.Add(control);
            return grid;
        }

        static Grid BaseRow()
        {
            var grid = new Grid { MinHeight = 62, Margin = new Thickness(18, 7, 16, 7) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            return grid;
        }

        static StackPanel LabelStack(string title, string subtitle, double subtitleRight)
        {
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 14.5,
                Foreground = UiTheme.TextBrush
            });
            if (!string.IsNullOrEmpty(subtitle))
            {
                left.Children.Add(new TextBlock
                {
                    Text = subtitle,
                    FontSize = 12,
                    Foreground = UiTheme.SubTextBrush,
                    Margin = new Thickness(0, 3, subtitleRight, 0),
                    TextWrapping = TextWrapping.Wrap
                });
            }
            return left;
        }

        static StackPanel FieldRow(string title, string subtitle, TextBox box)
        {
            var sp = new StackPanel { Margin = new Thickness(18, 10, 18, 10) };
            sp.Children.Add(new TextBlock { Text = title, FontSize = 14.5, Foreground = UiTheme.TextBrush });
            if (!string.IsNullOrEmpty(subtitle))
            {
                sp.Children.Add(new TextBlock
                {
                    Text = subtitle,
                    FontSize = 12,
                    Foreground = UiTheme.SubTextBrush,
                    Margin = new Thickness(0, 3, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });
            }
            box.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(box);
            return sp;
        }

        static HotkeyBox MakeHotkey(string value) => new HotkeyBox
        {
            Style = UiTheme.TextInputStyle,
            Width = 196,
            Height = 36,
            Padding = new Thickness(10, 0, 10, 0),
            Text = value
        };

        static TextBox MakeInput(string value) => new TextBox
        {
            Style = UiTheme.TextInputStyle,
            Height = 38,
            Text = value ?? ""
        };

        static TextBox MakeNumberInput(string value) => new TextBox
        {
            Style = UiTheme.TextInputStyle,
            Width = 80,
            Height = 36,
            Padding = new Thickness(8, 0, 8, 0),
            TextAlignment = TextAlignment.Center,
            Text = value ?? ""
        };

        static StackPanel WithUnit(TextBox box, string unit)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            panel.Children.Add(box);
            panel.Children.Add(new TextBlock
            {
                Text = unit,
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = UiTheme.SubTextBrush,
                FontSize = 13
            });
            return panel;
        }

        static StackPanel WithGestureSuffix(FrameworkElement control, string suffix)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            control.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(control);
            panel.Children.Add(new TextBlock
            {
                Text = suffix,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = UiTheme.SubTextBrush,
                FontSize = 12.5
            });
            return panel;
        }

        static ComboBox MakeModifierCombo(string value, string fallback)
        {
            string normalized = MouseModifier.Normalize(value, fallback);
            var combo = UiTheme.CreateComboBox();
            combo.Width = 190;
            combo.ItemsSource = MouseModifier.Choices;
            int idx = Array.IndexOf(MouseModifier.Choices, normalized);
            combo.SelectedIndex = idx >= 0 ? idx : Array.IndexOf(MouseModifier.Choices, fallback);
            return combo;
        }

        static string SelectedModifier(ComboBox combo, string fallback)
        {
            return combo.SelectedItem is string s && MouseModifier.Normalize(s, fallback) == s ? s : fallback;
        }

        static System.Drawing.Color ToDrawingColor(Color c)
        {
            return System.Drawing.Color.FromArgb(c.R, c.G, c.B);
        }

        void UpdateShadowSwatch()
        {
            if (_shadowSwatch == null) return;
            bool ok = AppConfig.TryNormalizeShadowColor(_shadowColor.Text, out _);
            var color = PinView.ParseShadowColor(_shadowColor.Text, Color.FromRgb(0x20, 0x96, 0xFF));
            _shadowSwatch.Background = new SolidColorBrush(color);
            _shadowSwatch.Opacity = ok ? 1.0 : 0.35;
        }

        void OnSave(object s, RoutedEventArgs e)
        {
            var cfg = App.Cfg;
            int wheelStep;
            if (_zoomStep.SelectedIndex == 1) wheelStep = 5;
            else if (_zoomStep.SelectedIndex == 2) wheelStep = 10;
            else if (_zoomStep.SelectedIndex == 3)
            {
                if (!int.TryParse((_zoomStepCustom.Text ?? "").Trim(), out wheelStep) || wheelStep < 1 || wheelStep > 100)
                {
                    MessageBox.Show(this, "自定义滚轮步进请输入 1 到 100 之间的整数百分比", "PinLite", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }
            else wheelStep = 0;

            if (!int.TryParse((_opacityStep.Text ?? "").Trim(), out int opacityStep) || opacityStep < 1 || opacityStep > 50)
            {
                MessageBox.Show(this, "不透明度步进请输入 1 到 50 之间的整数百分比", "PinLite", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!int.TryParse((_rotateStep.Text ?? "").Trim(), out int rotateStep) || rotateStep < 1 || rotateStep > 90)
            {
                MessageBox.Show(this, "旋转角度请输入 1 到 90 之间的整数度数", "PinLite", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!AppConfig.TryNormalizeShadowColor(_shadowColor.Text, out string shadowHex))
            {
                MessageBox.Show(this, "阴影颜色格式无效，请输入 #RRGGBB（例如 #2096FF）或点击“选择颜色”", "PinLite", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string opacityWheel = SelectedModifier(_opacityWheelMod, "Ctrl");
            string rotateWheel = SelectedModifier(_rotateWheelMod, "Shift");
            string mirrorWheel = SelectedModifier(_mirrorWheelMod, "Alt");
            string opacityReset = SelectedModifier(_opacityResetMod, "Ctrl");
            string rotateReset = SelectedModifier(_rotateResetMod, "Shift");
            string mirrorReset = SelectedModifier(_mirrorResetMod, "Alt");
            if (opacityWheel == rotateWheel || opacityWheel == mirrorWheel || rotateWheel == mirrorWheel)
            {
                MessageBox.Show(this, "滚轮区的不透明度、旋转、镜像三个修饰键不能相同（否则同一个滚轮无法区分操作）", "PinLite", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (opacityReset == rotateReset || opacityReset == mirrorReset || rotateReset == mirrorReset)
            {
                MessageBox.Show(this, "中键区的“恢复 100% 不透明度”“旋转复位”“镜像复位”不能用相同修饰键 + 中键，请改成不同修饰键", "PinLite", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            cfg.Hotkey = string.IsNullOrWhiteSpace(_shotKey.Text) ? "Ctrl+Shift+A" : _shotKey.Text.Trim();
            cfg.TranslateHotkey = string.IsNullOrWhiteSpace(_transKey.Text) ? "Ctrl+Shift+F" : _transKey.Text.Trim();

            var hotkeys = new[] { cfg.Hotkey, cfg.TranslateHotkey };
            foreach (string hotkey in hotkeys)
            {
                if (!HotkeyParser.TryParse(hotkey, out _, out _))
                {
                    MessageBox.Show(this, "快捷键格式无效：" + hotkey, "PinLite", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }
            if (hotkeys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != hotkeys.Length)
            {
                MessageBox.Show(this, "两个全局快捷键不能重复", "PinLite", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            bool oldStartup = cfg.RunAtStartup;
            cfg.RunAtStartup = _startup.IsChecked == true;
            cfg.CopyToClipboard = _copy.IsChecked == true;
            cfg.CleanupTempPng = _cleanup.IsChecked == true;
            cfg.ZoomAroundCursor = _zoomAround.IsChecked == true;
            cfg.MaxZoomPercent = _maxZoom.SelectedItem is ComboBoxItem zoomItem && zoomItem.Tag is int zoomValue
                ? AppConfig.NormalizeMaxZoom(zoomValue) : 2000;
            cfg.WheelZoomStepPercent = wheelStep;
            cfg.OpacityWheelModifier = opacityWheel;
            cfg.OpacityResetModifier = opacityReset;
            cfg.OpacityStepPercent = opacityStep;
            cfg.RotationWheelModifier = rotateWheel;
            cfg.RotationResetModifier = rotateReset;
            cfg.RotationStepDegrees = rotateStep;
            cfg.MirrorWheelModifier = mirrorWheel;
            cfg.MirrorResetModifier = mirrorReset;
            cfg.ShadowEnabled = _shadowEnabled.IsChecked == true;
            cfg.ShadowColor = shadowHex;
            cfg.ShadowRange = AppConfig.NormalizeShadowRange((int)Math.Round(_shadowRange.Value));
            cfg.Translate.Provider = _provider.SelectedIndex == 1 ? "baidu"
                : _provider.SelectedIndex == 2 ? "azure"
                : _provider.SelectedIndex == 3 ? "none" : "bing";
            cfg.Translate.OcrProvider = _ocrProvider.SelectedIndex == 1 ? "local"
                : _ocrProvider.SelectedIndex == 2 ? "ocrspace"
                : _ocrProvider.SelectedIndex == 3 ? "baidu" : "auto";
            cfg.Translate.OcrSpaceKey = _ocrKey.Text.Trim();
            cfg.Translate.OcrBaiduApiKey = _ocrBaiduKey.Text.Trim();
            cfg.Translate.OcrBaiduSecretKey = _ocrBaiduSecret.Text.Trim();
            cfg.Translate.Key = _key.Text.Trim();
            cfg.Translate.AppId = _appid.Text.Trim();
            cfg.Translate.Region = _region.Text.Trim();
            cfg.Translate.Target = _target.Text.Trim();
            try
            {
                StartupManager.Apply(cfg.RunAtStartup);
            }
            catch (Exception ex)
            {
                cfg.RunAtStartup = oldStartup;
                MessageBox.Show(this, "开机启动设置失败：" + ex.Message, "PinLite", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            cfg.Save();
            (Application.Current as App)?.ReloadConfig();
            Close();
        }
    }
}