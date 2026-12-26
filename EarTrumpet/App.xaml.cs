using EarTrumpet.DataModel;
using EarTrumpet.DataModel.WindowsAudio;
using EarTrumpet.Diagnosis;
using EarTrumpet.Extensibility;
using EarTrumpet.Extensibility.Hosting;
using EarTrumpet.Extensions;
using EarTrumpet.Interop;
using EarTrumpet.Interop.Helpers;
using EarTrumpet.UI.Helpers;
using EarTrumpet.UI.ViewModels;
using EarTrumpet.UI.Views;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace EarTrumpet
{
    public partial class App
    {
        public static bool IsShuttingDown { get; private set; }
        public static bool HasIdentity { get; private set; }
        public static bool HasDevIdentity { get; private set; }
        public static string PackageName { get; private set; }
        public static Version PackageVersion { get; private set; }
        public static TimeSpan Duration => s_appTimer.Elapsed;

        public FlyoutWindow FlyoutWindow { get; private set; }
        public DeviceCollectionViewModel CollectionViewModel { get; private set; }

        private static readonly Stopwatch s_appTimer = Stopwatch.StartNew();
        private FlyoutViewModel _flyoutViewModel;

        private ShellNotifyIcon _trayIcon;
        private WindowHolder _mixerWindow;
        private WindowHolder _settingsWindow;
        private ErrorReporter _errorReporter;
        private BluetoothVolumeMemory _bluetoothVolumeMemory;
        private VolumeOsdWindow _volumeOsd;

        // How long the hidden flyout stays cached before its window is released. A one-second
        // grace period keeps an immediate click from rebuilding the window, while the memory is
        // still handed back almost as soon as the flyout returns to the tray.
        private static readonly TimeSpan FlyoutIdleTimeout = TimeSpan.FromSeconds(1);
        private DispatcherTimer _flyoutIdleTimer;

        [DllImport("psapi.dll")]
        private static extern bool EmptyWorkingSet(IntPtr hProcess);

        public static AppSettings Settings { get; private set; }

        private void OnAppStartup(object sender, StartupEventArgs e)
        {
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            // The flyout window is closed and rebuilt when it goes idle. WPF's default
            // OnLastWindowClose would treat that as a request to exit the whole tray app, so
            // lifetime is tied to the explicit Shutdown() in the tray menu instead.
            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            if (TryRunVolumeOsdPreview(e.Args))
            {
                // Preview mode is self contained: it shows the overlay once and shuts down.
                return;
            }

            Exit += (_, __) => IsShuttingDown = true;
            HasIdentity = PackageHelper.CheckHasIdentity();
            HasDevIdentity = PackageHelper.HasDevIdentity();
            PackageVersion = PackageHelper.GetVersion(HasIdentity);
            PackageName = PackageHelper.GetFamilyName(HasIdentity);

            Settings = new AppSettings();
            _errorReporter = new ErrorReporter();

            if (SingleInstanceAppMutex.TakeExclusivity())
            {
                Exit += (_, __) => SingleInstanceAppMutex.ReleaseExclusivity();

                try
                {
                    ContinueStartup();
                }
                catch (Exception ex) when (IsCriticalFontLoadFailure(ex))
                {
                    ErrorReporter.LogWarning(ex);
                    OnCriticalFontLoadFailure();
                }
            }
            else
            {
                Shutdown();
            }
        }

        private void ContinueStartup()
        {
            ((UI.Themes.Manager)Resources["ThemeManager"]).Load();

            var deviceManager = WindowsAudioFactory.Create(AudioDeviceKind.Playback);
            deviceManager.Loaded += (_, __) => CompleteStartup();
            CollectionViewModel = new DeviceCollectionViewModel(deviceManager, Settings);
            // Watches Bluetooth endpoints so their volume survives a disconnect/reconnect.
            _bluetoothVolumeMemory = new BluetoothVolumeMemory(deviceManager, Settings);

            // The volume overlay is created on the first restore. Most launches never show it, and
            // a WPF window is a comparatively heavy object to keep resident for an event that may
            // not happen during the whole session.
            _bluetoothVolumeMemory.VolumeRestored += OnVolumeRestored;

            _trayIcon = new ShellNotifyIcon(new TaskbarIconSource(CollectionViewModel, Settings));
            Exit += (_, __) => _trayIcon.IsVisible = false;
            CollectionViewModel.TrayPropertyChanged += () => _trayIcon.SetTooltip(CollectionViewModel.GetTrayToolTip());

            // 轻量模式（默认开启）下，浮层窗口在首次打开时才创建（见 OpenFlyout）；
            // 关闭时沿用原先的常驻窗口，启动后第一次打开没有额外延迟。
            _flyoutViewModel = new FlyoutViewModel(CollectionViewModel, () => _trayIcon.SetFocus(), Settings);
            _flyoutViewModel.StateChanged += OnFlyoutStateChanged;
            _flyoutIdleTimer = new DispatcherTimer { Interval = FlyoutIdleTimeout };
            _flyoutIdleTimer.Tick += OnFlyoutIdleTimerTick;
            Settings.LightweightModeChanged += OnLightweightModeChanged;

            if (!Settings.LightweightMode)
            {
                EnsureFlyoutWindow();
            }
        }

        private void EnsureFlyoutWindow()
        {
            if (FlyoutWindow == null)
            {
                // Show/Hide pumps messages, so this used to be done last during startup.
                FlyoutWindow = new FlyoutWindow(_flyoutViewModel);
                FlyoutWindow.Initialize();
            }
        }

        private void OpenFlyout(InputType inputType)
        {
            _flyoutIdleTimer.Stop();
            EnsureFlyoutWindow();
            _flyoutViewModel.OpenFlyout(inputType);
        }

        private void OnLightweightModeChanged(object sender, bool enabled)
        {
            if (!enabled)
            {
                // 关闭轻量模式：不再回收，并把浮层重新常驻。这个回调可能来自设置复选框的绑定更新，
                // 延后到下一次分发再创建窗口更稳妥。
                _flyoutIdleTimer.Stop();
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    if (!Settings.LightweightMode)
                    {
                        EnsureFlyoutWindow();
                    }
                }));
                return;
            }

            // 开启轻量模式：如果浮层已经常驻且处于隐藏状态，排进空闲队列，空闲超时后释放。
            if (FlyoutWindow != null && _flyoutViewModel.State == FlyoutViewState.Hidden)
            {
                _flyoutIdleTimer.Stop();
                _flyoutIdleTimer.Start();
            }
        }

        private void OnFlyoutStateChanged(object sender, object e)
        {
            // Start the countdown once the flyout is fully closed; any other state cancels it.
            if (Settings.LightweightMode && _flyoutViewModel.State == FlyoutViewState.Hidden)
            {
                _flyoutIdleTimer.Stop();
                _flyoutIdleTimer.Start();
            }
            else
            {
                _flyoutIdleTimer.Stop();
            }
        }

        private void OnFlyoutIdleTimerTick(object sender, EventArgs e)
        {
            _flyoutIdleTimer.Stop();
            if (!Settings.LightweightMode || FlyoutWindow == null || _flyoutViewModel.State != FlyoutViewState.Hidden)
            {
                return;
            }

            FlyoutWindow.DisposeForIdle();
            FlyoutWindow = null;

            // Collect now: the WPF window owns native rendering resources behind finalizable
            // wrappers, and waiting for a natural GC would keep the memory attributed for longer.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            // Hand the now-unused pages back to the OS rather than keeping them resident for an
            // idle tray icon. They fault back in on demand the next time the flyout opens.
            EmptyWorkingSet(Process.GetCurrentProcess().Handle);
        }

        private void OnVolumeRestored(object sender, VolumeRestoredEventArgs e)
        {
            // Raised from wherever the audio manager reports device changes; the overlay is UI.
            Dispatcher.BeginInvoke((Action)(() =>
            {
                if (_volumeOsd == null)
                {
                    _volumeOsd = new VolumeOsdWindow();
                }
                _volumeOsd.ShowVolume(e.Volume, e.IsMuted);
            }));
        }

        /// <summary>
        /// Handles "--volume-osd-preview [percent]": shows the volume overlay once, then quits.
        ///
        /// Without this the overlay is only reachable by physically reconnecting a Bluetooth
        /// device, which makes it awkward to look at and impossible to check from a script.
        /// It runs before the single-instance mutex on purpose, so it works while EarTrumpet is
        /// already running.
        /// </summary>
        private bool TryRunVolumeOsdPreview(string[] args)
        {
            const string flag = "--volume-osd-preview";
            var index = (args == null) ? -1 :
                Array.FindIndex(args, a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                return false;
            }

            var volume = 50;
            if (index + 1 < args.Length && int.TryParse(args[index + 1], out var requested))
            {
                volume = Math.Max(0, Math.Min(100, requested));
            }

            // Naming a palette makes both of them checkable without touching the Windows theme.
            var theme = VolumeOsdTheme.System;
            if (args.Any(a => string.Equals(a, "--dark", StringComparison.OrdinalIgnoreCase)))
            {
                theme = VolumeOsdTheme.Dark;
            }
            else if (args.Any(a => string.Equals(a, "--light", StringComparison.OrdinalIgnoreCase)))
            {
                theme = VolumeOsdTheme.Light;
            }

            var preview = new VolumeOsdWindow();
            preview.ShowVolume(volume, volume <= 0, theme);

            // Report where it landed. Positioning an overlay across DPI scales is fiddly, and
            // this is the only way to check it without watching the screen.
            var reportTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            reportTimer.Tick += (_, __) =>
            {
                reportTimer.Stop();
                try
                {
                    var dpi = VisualTreeHelper.GetDpi(preview);
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "eartrumpet-volume-osd-preview.txt"),
                        $"workArea={SystemParameters.WorkArea} virtualScreen={SystemParameters.VirtualScreenLeft},{SystemParameters.VirtualScreenTop},{SystemParameters.VirtualScreenWidth},{SystemParameters.VirtualScreenHeight}\n" +
                        $"window Left={preview.Left} Top={preview.Top} Width={preview.Width} Height={preview.Height} actual={preview.ActualWidth}x{preview.ActualHeight}\n" +
                        $"dpi={dpi.PixelsPerDip} scaleX={dpi.DpiScaleX} scaleY={dpi.DpiScaleY} isVisible={preview.IsVisible} opacity={preview.Opacity}\n" +
                        $"theme={theme} systemLight={DataModel.SystemSettings.IsSystemLightTheme} appLight={DataModel.SystemSettings.IsLightTheme}");
                }
                catch (Exception ex)
                {
                    Trace.WriteLine($"Volume OSD preview report failed: {ex.Message}");
                }
            };
            reportTimer.Start();

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            timer.Tick += (_, __) =>
            {
                timer.Stop();
                preview.Close();
                Shutdown();
            };
            timer.Start();

            return true;
        }

        private void CompleteStartup()
        {
            AddonManager.Load(shouldLoadInternalAddons: HasDevIdentity);
            Exit += (_, __) => AddonManager.Shutdown();
#if DEBUG
            DebugHelpers.Add();
#endif
            _mixerWindow = new WindowHolder(CreateMixerExperience);
            _settingsWindow = new WindowHolder(CreateSettingsExperience);

            Settings.FlyoutHotkeyTyped += () => OpenFlyout(InputType.Keyboard);
            Settings.MixerHotkeyTyped += () => _mixerWindow.OpenOrClose();
            Settings.SettingsHotkeyTyped += () => _settingsWindow.OpenOrBringToFront();
            Settings.AbsoluteVolumeUpHotkeyTyped += AbsoluteVolumeIncrement;
            Settings.AbsoluteVolumeDownHotkeyTyped += AbsoluteVolumeDecrement;
            Settings.RegisterHotkeys();

            _trayIcon.PrimaryInvoke += (_, type) => OpenFlyout(type);
            _trayIcon.SecondaryInvoke += (_, args) => _trayIcon.ShowContextMenu(GetTrayContextMenuItems(), args.Point);
            _trayIcon.TertiaryInvoke += (_, __) => CollectionViewModel.Default?.ToggleMute.Execute(null);
            _trayIcon.Scrolled += trayIconScrolled;
            _trayIcon.SetTooltip(CollectionViewModel.GetTrayToolTip());
            _trayIcon.IsVisible = true;

            DisplayFirstRunExperience();
        }

        private void trayIconScrolled(object _, int wheelDelta)
        {
            // NotLoaded means the flyout has not been built yet, which is as closed as it gets.
            var flyoutIsClosed = _flyoutViewModel.State == FlyoutViewState.Hidden || _flyoutViewModel.State == FlyoutViewState.NotLoaded;
            if (Settings.UseScrollWheelInTray && (!Settings.UseGlobalMouseWheelHook || flyoutIsClosed))
            {
                var hWndTray = WindowsTaskbar.GetTrayToolbarWindowHwnd();
                var hWndTooltip = User32.SendMessage(hWndTray, User32.TB_GETTOOLTIPS, IntPtr.Zero, IntPtr.Zero);
                User32.SendMessage(hWndTooltip, User32.TTM_POPUP, IntPtr.Zero, IntPtr.Zero);
                
                CollectionViewModel.Default?.IncrementVolume(Math.Sign(wheelDelta) * 2);
            }
        }

        private void DisplayFirstRunExperience()
        {
            if (!Settings.HasShownFirstRun
#if DEBUG
                || Keyboard.IsKeyDown(Key.LeftCtrl)
#endif
                )
            {
                Trace.WriteLine($"App DisplayFirstRunExperience Showing welcome dialog");
                Settings.HasShownFirstRun = true;

                var dialog = new DialogWindow { DataContext = new WelcomeViewModel() };
                dialog.Show();
                dialog.RaiseWindow();
            }
        }

        private bool IsCriticalFontLoadFailure(Exception ex)
        {
            return ex.StackTrace.Contains("MS.Internal.Text.TextInterface.FontFamily.GetFirstMatchingFont") ||
                   ex.StackTrace.Contains("MS.Internal.Text.Line.Format");
        }

        private void OnCriticalFontLoadFailure()
        {
            Trace.WriteLine($"App OnCriticalFontLoadFailure");

            new Thread(() =>
            {
                if (MessageBox.Show(
                    EarTrumpet.Properties.Resources.CriticalFailureFontLookupHelpText,
                    EarTrumpet.Properties.Resources.CriticalFailureDialogHeaderText,
                    MessageBoxButton.OKCancel,
                    MessageBoxImage.Error,
                    MessageBoxResult.OK) == MessageBoxResult.OK)
                {
                    Trace.WriteLine($"App OnCriticalFontLoadFailure OK");
                    ProcessHelper.StartNoThrow("https://eartrumpet.app/jmp/fixfonts");
                }
                Environment.Exit(0);
            }).Start();

            // Stop execution because callbacks to the UI thread will likely cause another cascading font error.
            new AutoResetEvent(false).WaitOne();
        }

        private IEnumerable<ContextMenuItem> GetTrayContextMenuItems()
        {
            var ret = new List<ContextMenuItem>(CollectionViewModel.AllDevices.OrderBy(x => x.DisplayName).Select(dev => new ContextMenuItem
            {
                DisplayName = dev.DisplayName,
                IsChecked = dev.Id == CollectionViewModel.Default?.Id,
                Command = new RelayCommand(() => dev.MakeDefaultDevice()),
            }));

            if (!ret.Any())
            {
                ret.Add(new ContextMenuItem
                {
                    DisplayName = EarTrumpet.Properties.Resources.ContextMenuNoDevices,
                    IsEnabled = false,
                });
            }

            ret.AddRange(new List<ContextMenuItem>
                {
                    new ContextMenuSeparator(),
                    new ContextMenuItem
                    {
                        DisplayName = EarTrumpet.Properties.Resources.WindowsLegacyMenuText,
                        Children = new List<ContextMenuItem>
                        {
                            new ContextMenuItem { DisplayName = EarTrumpet.Properties.Resources.LegacyVolumeMixerText, Command =  new RelayCommand(LegacyControlPanelHelper.StartLegacyAudioMixer) },
                            new ContextMenuItem { DisplayName = EarTrumpet.Properties.Resources.PlaybackDevicesText, Command = new RelayCommand(() => LegacyControlPanelHelper.Open("playback")) },
                            new ContextMenuItem { DisplayName = EarTrumpet.Properties.Resources.RecordingDevicesText, Command = new RelayCommand(() => LegacyControlPanelHelper.Open("recording")) },
                            new ContextMenuItem { DisplayName = EarTrumpet.Properties.Resources.SoundsControlPanelText, Command = new RelayCommand(() => LegacyControlPanelHelper.Open("sounds")) },
                            new ContextMenuItem { DisplayName = EarTrumpet.Properties.Resources.OpenSoundSettingsText, Command = new RelayCommand(() => SettingsPageHelper.Open("sound")) },
                            new ContextMenuItem {
                                DisplayName = Environment.OSVersion.IsAtLeast(OSVersions.Windows11) ?
                                    EarTrumpet.Properties.Resources.OpenAppsVolume_Windows11_Text
                                    : EarTrumpet.Properties.Resources.OpenAppsVolume_Windows10_Text, Command = new RelayCommand(() => SettingsPageHelper.Open("apps-volume")) },
                        },
                    },
                    new ContextMenuSeparator(),
                });

            var addonItems = AddonManager.Host.TrayContextMenuItems?.OrderBy(x => x.NotificationAreaContextMenuItems.FirstOrDefault()?.DisplayName).SelectMany(ext => ext.NotificationAreaContextMenuItems);
            if (addonItems != null && addonItems.Any())
            {
                ret.AddRange(addonItems);
                ret.Add(new ContextMenuSeparator());
            }

            ret.AddRange(new List<ContextMenuItem>
                {
                    new ContextMenuItem { DisplayName = EarTrumpet.Properties.Resources.FullWindowTitleText, Command = new RelayCommand(_mixerWindow.OpenOrBringToFront) },
                    new ContextMenuItem { DisplayName = EarTrumpet.Properties.Resources.SettingsWindowText, Command = new RelayCommand(_settingsWindow.OpenOrBringToFront) },
                    new ContextMenuItem { DisplayName = EarTrumpet.Properties.Resources.ContextMenuExitTitle, Command = new RelayCommand(Shutdown) },
                });
            return ret;
        }

        private Window CreateSettingsExperience()
        {
            var defaultCategory = new SettingsCategoryViewModel(
                EarTrumpet.Properties.Resources.SettingsCategoryTitle,
                "\xE71D",
                EarTrumpet.Properties.Resources.SettingsDescriptionText,
                null,
                new SettingsPageViewModel[]
                    {
                        new EarTrumpetShortcutsPageViewModel(Settings),
                        new EarTrumpetMouseSettingsPageViewModel(Settings),
                        new EarTrumpetStartupSettingsPageViewModel(),
                        new EarTrumpetDeviceSettingsPageViewModel(_bluetoothVolumeMemory),
                        new EarTrumpetCommunitySettingsPageViewModel(Settings),
                        new EarTrumpetLegacySettingsPageViewModel(Settings),
                        new EarTrumpetAboutPageViewModel(() => _errorReporter.DisplayDiagnosticData())
                    });

            var allCategories = new List<SettingsCategoryViewModel>();
            allCategories.Add(defaultCategory);

            if (AddonManager.Host.SettingsItems != null)
            {
                allCategories.AddRange(AddonManager.Host.SettingsItems.Select(a => CreateAddonSettingsPage(a)));
            }

            var viewModel = new SettingsViewModel(EarTrumpet.Properties.Resources.SettingsWindowText, allCategories);
            return new SettingsWindow { DataContext = viewModel };
        }

        private SettingsCategoryViewModel CreateAddonSettingsPage(IEarTrumpetAddonSettingsPage addonSettingsPage)
        {
            var addon = (EarTrumpetAddon)addonSettingsPage;
            var category = addonSettingsPage.GetSettingsCategory();

            if (!addon.IsInternal())
            {
                category.Pages.Add(new AddonAboutPageViewModel(addon));
            }
            return category;
        }

        private Window CreateMixerExperience() => new FullWindow { DataContext = new FullWindowViewModel(CollectionViewModel) };

        private void AbsoluteVolumeIncrement()
        {
            foreach (var device in CollectionViewModel.AllDevices.Where(d => !d.IsMuted || d.IsAbsMuted))
            {
                // in any case this device is not abs muted anymore
                device.IsAbsMuted = false;
                device.IncrementVolume(2);
            }
        }

        private void AbsoluteVolumeDecrement()
        {
            foreach (var device in CollectionViewModel.AllDevices.Where(d => !d.IsMuted))
            {
                // if device is not muted but will be muted by 
                bool wasMuted = device.IsMuted;
                // device.IncrementVolume(-2);
                device.Volume -= 2;
                // if device is muted by this absolute down
                // .IsMuted is not already updated
                if (!wasMuted == (device.Volume <= 0))
                {
                    device.IsAbsMuted = true;
                }
            }
        }
    }
}
