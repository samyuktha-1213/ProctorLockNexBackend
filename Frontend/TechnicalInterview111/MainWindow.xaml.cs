using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading; 
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;
using TechnicalInterview.Services;

namespace TechnicalInterview
{
    public partial class MainWindow : Window
    {
        // Delegate for the keyboard hook
        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        // Whitelist of allowed processes - only these will be allowed to run
        private readonly HashSet<string> allowedProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // System processes
            "System", "smss", "csrss", "wininit", "services", "lsass", "svchost",
            "winlogon", "fontdrvhost", "dwm", "TextInputHost", "explorer", "SearchHost",
            "ShellExperienceHost", "ApplicationFrameHost", "RuntimeBroker",
            "sihost", "taskhostw", "conhost", "dllhost", "ctfmon","msvsmon", "visual Studio",      
            // .NET and Visual Studio related (for development)
            "devenv", "vshost", "MSBuild", "ServiceHub", "PerfWatson2","Cursor", "dotnet","Code","chrome","msedge","firefox","opera","iexplore","MicrosoftEdge","MicrosoftEdgeCP","MicrosoftEdgeUpdate",
            // Database tools
            "MongoDBCompass"
            
            // Our own process - will be filled in at runtime
            // "SafeExamBrowser" or actual executable name
        };

        // Background periodic checking
        private DispatcherTimer appCheckTimer;
        private DispatcherTimer examTimer;
        private bool examModeActive = false;
        private const int CHECK_INTERVAL_MS = 5000; // Check every 5 seconds

        // Import necessary Windows API functions
        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private const int HOTKEY_ID = 1;
        private const uint MOD_ALT = 0x0001;
        private const uint VK_TAB = 0x09;
        private const int VK_SNAPSHOT = 0x2C; // Add Print Screen key constant
        private const int SC_PRINTSCREEN = 0x0001; // Add Print Screen system command constant

        private HwndSource _source;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private const int HWND_TOPMOST = -1;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_SHOWWINDOW = 0x0040;

        [DllImport("user32.dll")]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll")]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        private static extern bool GetKeyboardState(byte[] lpKeyState);

        [DllImport("user32.dll")]
        private static extern short GetKeyState(int nVirtKey);

        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int VK_ESCAPE = 0x1B;
        private const int VK_LWIN = 0x5B;
        private const int VK_RWIN = 0x5C;
        private const int VK_LMENU = 0xA4;
        private const int VK_RMENU = 0xA5;

        private static IntPtr _hookID = IntPtr.Zero;
        private static LowLevelKeyboardProc _proc = HookCallback;

        private AuthenticationService _authService;

        public MainWindow()
        {
            InitializeComponent();
            _authService = AuthenticationService.SharedInstance; // Use shared instance

            // Initialize exam timer
            examTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            examTimer.Tick += ExamTimer_Tick;

            // this.Closing += (s, e) => cameraControl.StopCamera();

            // Add our own process name to the allowed list
            string currentProcessName = Process.GetCurrentProcess().ProcessName;
            allowedProcesses.Add(currentProcessName);

            // Setup the background app checking timer
            appCheckTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(CHECK_INTERVAL_MS)
            };
            appCheckTimer.Tick += AppCheckTimer_Tick;

            // Register for application closing event
            this.Closing += MainWindow_Closing;

            // Add Ctrl+C handler
            Console.CancelKeyPress += (sender, e) =>
            {
                e.Cancel = true; // Prevent the default Ctrl+C behavior
                Application.Current.Dispatcher.Invoke(() =>
                {
                    this.Close();
                });
            };

            // Initial detection
            DetectRunningApps();

            this.Loaded += MainWindow_Loaded;
            this.PreviewKeyDown += MainWindow_PreviewKeyDown;
            this.SourceInitialized += MainWindow_SourceInitialized;
        }

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            // Set up the window hook for hotkey registration
            _source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            _source.AddHook(HwndHook);

            // Register Alt+Tab hotkey
            RegisterHotKey(_source.Handle, HOTKEY_ID, MOD_ALT, VK_TAB);

            // Initial detection of running apps
            DetectRunningApps();

            // Check if this application was launched from SafeExamBrowser (indicating Round 1 completion)
            // If launched from SafeExamBrowser, automatically start the interview
            string[] args = Environment.GetCommandLineArgs();
            bool launchedFromSafeExamBrowser = args.Length > 1 && args[1] == "--from-safebrowser";
            
            if (launchedFromSafeExamBrowser)
            {
                Console.WriteLine("Technical Interview launched from SafeExamBrowser. Starting interview automatically...");
                
                // Hide the main window immediately - we don't want to show the system check page
                this.Hide();
                
                // Automatically start the interview after a short delay to ensure UI is ready
                await Task.Delay(1000);
                
                // Simulate clicking the start interview button
                Console.WriteLine("Calling StartInterviewButton_Click...");
                StartInterviewButton_Click(null, null);
                Console.WriteLine("StartInterviewButton_Click completed");
            }
            else
            {
                Console.WriteLine("Technical Interview application loaded. Ready to start interview.");
            }
        }

        private void MainWindow_SourceInitialized(object sender, EventArgs e)
        {
            // Get the window handle
            IntPtr handle = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle)?.AddHook(WindowProc);
        }

        private IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_SYSCOMMAND = 0x0112;
            
            if (msg == WM_SYSCOMMAND)
            {
                int command = wParam.ToInt32() & 0xFFF0;
                if (command == SC_PRINTSCREEN)
                {
                    handled = true;
                    return IntPtr.Zero;
                }
            }
            return IntPtr.Zero;
        }

        private void MainWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {

            // ─────── STOP CAMERA ───────
            // cameraControl.StopCamera();
            // ───────────────────────────


            // Cleanup when closing
            if (_hookID != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hookID);
                _hookID = IntPtr.Zero;
            }

            // Stop the timer
            appCheckTimer.Stop();

            // Unregister the hotkey when the window is closing
            if (_source != null)
            {
                UnregisterHotKey(_source.Handle, HOTKEY_ID);
            }
        }

        private void AppCheckTimer_Tick(object sender, EventArgs e)
        {
            if (examModeActive)
            {
                // When in exam mode, automatically close unauthorized processes
                CloseUnauthorizedProcesses(true);
                KillTaskManager();
            }
        }

        private void DetectRunningApps()
        {
            runningAppsList.Items.Clear();

            // Get list of unauthorized processes
            List<Process> unauthorizedProcesses = GetUnauthorizedProcesses();

            Console.WriteLine($"Found {unauthorizedProcesses.Count} unauthorized processes");

            foreach (var process in unauthorizedProcesses)
            {
                try
                {
                    ListBoxItem item = new ListBoxItem();
                    
                    // Get process details
                    string processTitle = process.MainWindowTitle;
                    string processName = process.ProcessName;
                    
                    // Special handling for browsers
                    if (IsBrowserProcess(process))
                    {
                        processName = GetBrowserKey(process);
                        processTitle = "Browser Window";
                    }

                    TextBlock appName = new TextBlock
                    {
                        Text = !string.IsNullOrEmpty(processTitle)
                               ? $"{processName} - {processTitle}"
                               : processName,
                        VerticalAlignment = VerticalAlignment.Center
                    };

                    item.Content = appName;
                    item.Tag = process.Id;

                    runningAppsList.Items.Add(item);
                    Console.WriteLine($"Added to list: {processName} - {processTitle}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error adding {process.ProcessName} to list: {ex.Message}");
                }
            }

            UpdateWarningMessage();
        }

        private void UpdateWarningMessage()
        {
            if (runningAppsList.Items.Count == 0)
            {
                warningMessage.Text = "No background applications detected. You can start the exam.";
                warningMessage.Foreground = Brushes.Green;
                startExamButton.IsEnabled = true;
            }
            else
            {
                warningMessage.Text = $"{runningAppsList.Items.Count} background applications detected. Please click the 'Close All Apps' button to close these applications before starting the exam.";
                warningMessage.Foreground = Brushes.Red;
                startExamButton.IsEnabled = false;
            }
        }

        private List<Process> GetUnauthorizedProcesses()
        {
            Dictionary<string, Process> unauthorizedProcesses = new Dictionary<string, Process>();
            Process[] allProcesses = Process.GetProcesses();

            Console.WriteLine($"Total processes found: {allProcesses.Length}");

            foreach (var process in allProcesses)
            {
                try
                {
                    // Debug: Print process information
                    Console.WriteLine($"Checking process: {process.ProcessName} - Title: {process.MainWindowTitle}");

                    // Skip allowed processes
                    if (allowedProcesses.Contains(process.ProcessName))
                    {
                        Console.WriteLine($"Skipping allowed process: {process.ProcessName}");
                        continue;
                    }

                    // Special handling for browsers
                    if (IsBrowserProcess(process))
                    {
                        // For browsers, we only want to add the main process
                        if (IsMainBrowserProcess(process))
                        {
                            string key = GetBrowserKey(process);
                            if (!unauthorizedProcesses.ContainsKey(key))
                            {
                                Console.WriteLine($"Adding main browser process: {process.ProcessName}");
                                unauthorizedProcesses.Add(key, process);
                            }
                        }
                        continue;
                    }

                    // Skip processes without a main window title
                    if (string.IsNullOrEmpty(process.MainWindowTitle))
                    {
                        Console.WriteLine($"Skipping process without window title: {process.ProcessName}");
                        continue;
                    }

                    // Skip processes with empty window titles
                    if (process.MainWindowTitle.Trim() == "")
                    {
                        Console.WriteLine($"Skipping process with empty window title: {process.ProcessName}");
                        continue;
                    }

                    // Skip system processes
                    if (IsSystemProcess(process))
                    {
                        Console.WriteLine($"Skipping system process: {process.ProcessName}");
                        continue;
                    }

                    // Get process path
                    string processPath = "";
                    try
                    {
                        processPath = process.MainModule?.FileName ?? string.Empty;
                    }
                    catch
                    {
                        processPath = "Access denied";
                    }

                    // Skip processes from system directories
                    if (processPath.StartsWith(@"C:\Windows\", StringComparison.OrdinalIgnoreCase) ||
                        processPath.StartsWith(@"C:\Program Files\", StringComparison.OrdinalIgnoreCase) ||
                        processPath.StartsWith(@"C:\Program Files (x86)\", StringComparison.OrdinalIgnoreCase))
                    {
                        Console.WriteLine($"Skipping system directory process: {process.ProcessName} from {processPath}");
                        continue;
                    }

                    // Add to the unauthorized list
                    Console.WriteLine($"Adding unauthorized process: {process.ProcessName} - {process.MainWindowTitle}");
                    unauthorizedProcesses.Add(process.ProcessName, process);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error processing {process.ProcessName}: {ex.Message}");
                }
            }

            return unauthorizedProcesses.Values.ToList();
        }

        private bool IsBrowserProcess(Process process)
        {
            string[] browserProcesses = new[]
            {
                "msedge", "chrome", "firefox", "iexplore", "opera",
                "MicrosoftEdge", "MicrosoftEdgeCP", "MicrosoftEdgeUpdate"
            };

            return browserProcesses.Contains(process.ProcessName, StringComparer.OrdinalIgnoreCase);
        }

        private bool IsMainBrowserProcess(Process process)
        {
            // For Edge, the main process is usually the one with the window title
            if (process.ProcessName.Equals("msedge", StringComparison.OrdinalIgnoreCase) ||
                process.ProcessName.Equals("MicrosoftEdge", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrEmpty(process.MainWindowTitle) && 
                       !process.ProcessName.Contains("CP") && 
                       !process.ProcessName.Contains("Update");
            }

            // For other browsers, similar logic can be added
            return true;
        }

        private string GetBrowserKey(Process process)
        {
            // Create a unique key for the browser
            if (process.ProcessName.Equals("msedge", StringComparison.OrdinalIgnoreCase) ||
                process.ProcessName.Equals("MicrosoftEdge", StringComparison.OrdinalIgnoreCase))
            {
                return "Microsoft Edge";
            }
            // Add other browsers as needed
            return process.ProcessName;
        }

        private bool IsSystemProcess(Process process)
        {
            try
            {
                // Skip processes with specific names that are typically system services
                string[] systemProcessNames = new[]
                {
                    "ServiceHub", "svchost", "RuntimeBroker", "dllhost", "conhost",
                    "csrss", "wininit", "services", "lsass", "smss", "winlogon",
                    "fontdrvhost", "dwm", "TextInputHost", "SearchHost", "ShellExperienceHost",
                    "ApplicationFrameHost", "sihost", "taskhostw", "ctfmon", "msvsmon",
                    "explorer", "System", "Registry", "Memory Compression", "WmiPrvSE",
                    "spoolsv", "WUDFHost", "WmiApSrv", "WmiPrvSE", "WmiPrvSE",
                    "WmiPrvSE", "WmiPrvSE", "WmiPrvSE", "WmiPrvSE", "WmiPrvSE"
                };

                if (systemProcessNames.Contains(process.ProcessName, StringComparer.OrdinalIgnoreCase))
                {
                    Console.WriteLine($"Process {process.ProcessName} is in system process list");
                    return true;
                }

                

                // Skip processes with minimal resource usage
                if (process.WorkingSet64 < 5 * 1024 * 1024) // Less than 5MB of RAM
                {
                    Console.WriteLine($"Process {process.ProcessName} has low memory usage: {process.WorkingSet64 / 1024 / 1024}MB");
                    return true;
                }

                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error checking if {process.ProcessName} is system process: {ex.Message}");
                return true;
            }
        }

        private void CloseUnauthorizedProcesses(bool automatic = false)
        {
            List<Process> unauthorizedProcesses = GetUnauthorizedProcesses();
            int closedCount = 0;

            foreach (var process in unauthorizedProcesses)
            {
                try
                {
                    process.Kill();
                    closedCount++;
                }
                catch { }
            }

            if (automatic && closedCount > 0)
            {
                // Show notification that processes were closed (but don't disrupt the exam)
                statusText.Text = $"Closed {closedCount} unauthorized application(s)";
                statusMessage.Visibility = Visibility.Visible;

                // Hide the message after a few seconds
                DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                timer.Tick += (s, e) =>
                {
                    statusMessage.Visibility = Visibility.Collapsed;
                    (s as DispatcherTimer).Stop();
                };
                timer.Start();
            }

            // If not in exam mode, refresh the UI list
            if (!examModeActive)
            {
                DetectRunningApps();
            }
        }

        private void KillApp_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            int processId = (int)button.Tag;

            try
            {
                Process process = Process.GetProcessById(processId);
                process.Kill();
                
                // Remove the item from the list
                var listBoxItem = FindParent<ListBoxItem>(button);
                if (listBoxItem != null && listBoxItem.Parent != null)
                {
                    runningAppsList.Items.Remove(listBoxItem.DataContext);
                }
                
                // Update warning message
                UpdateWarningMessage();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error closing application: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private T FindParent<T>(DependencyObject child) where T : DependencyObject
        {
            DependencyObject parent = VisualTreeHelper.GetParent(child);
            if (parent == null) return null;

            if (parent is T parentOfType)
                return parentOfType;

            return FindParent<T>(parent);
        }

        private void CloseAllButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var processes = GetRunningProcesses();
                
                // Kill all processes
                foreach (var process in processes)
                {
                    try
                    {
                        process.Kill();
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error closing process {process.ProcessName}: {ex.Message}");
                    }
                }

                // Clear the list and update UI
                runningAppsList.Items.Clear();
                UpdateWarningMessage();
                startExamButton.IsEnabled = runningAppsList.Items.Count == 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error closing applications: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            DetectRunningApps();
        }

        private void StartExam_Click(object sender, RoutedEventArgs e)
        {
            // Close all unauthorized processes
            CloseUnauthorizedProcesses();

            // Switch to exam mode
            examModeActive = true;
            preExamGrid.Visibility = Visibility.Collapsed;
            examGrid.Visibility = Visibility.Visible;

            // Start the background checking timer
            appCheckTimer.Start();

            // Hook keyboard to prevent Alt+Tab and other shortcuts
            HookKeyboard();

            // Make window topmost
            this.Topmost = true;

            // Show status message
            statusMessage.Visibility = Visibility.Visible;
            statusText.Text = "Exam mode activated. All unauthorized applications have been closed.";
            statusText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CAF50")); // Material Design Green

            // Make window non-resizable and non-movable
            this.ResizeMode = ResizeMode.NoResize;
            this.WindowStyle = WindowStyle.None;
            this.Topmost = true;
            this.WindowState = WindowState.Maximized;
            this.PreviewKeyDown += MainWindow_PreviewKeyDown;


        }



        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (!examModeActive) return;

            // Special admin exit combination: Ctrl+Shift+X
            if (Keyboard.IsKeyDown(Key.LeftCtrl) &&
                Keyboard.IsKeyDown(Key.LeftShift) &&
                e.Key == Key.X)
            {
                e.Handled = true; // Prevent the key from being processed further
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        ExitExamMode();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Error exiting exam mode: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }));
                return;
            }

            // Block other Ctrl/Alt combos
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control ||
                (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt)
            {
                e.Handled = true;
            }
        }



        // Admin exit functionality commented out
        /*
        private void ExitButton_Click(object sender, RoutedEventArgs e)
        {
            if (adminPasswordBox.Password == "admin123")
            {
                ExitExamMode();
            }
            else
            {
                MessageBox.Show("Invalid admin password!", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                adminPasswordBox.Password = "";
            }
        }
        */

        // Admin functionality commented out
        /*
        private void AdminPasswordBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                ExitButton_Click(sender, e);
            }
        }
        */

        private void ExitExamMode()
        {
            try
            {
                // Stop the periodic checking
                appCheckTimer.Stop();

                // Remove keyboard hook
                if (_hookID != IntPtr.Zero)
                {
                    UnhookWindowsHookEx(_hookID);
                    _hookID = IntPtr.Zero;
                }

                // Set shutdown mode to prevent window closing events
                Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;

                // Close all windows
                foreach (Window window in Application.Current.Windows)
                {
                    window.Close();
                }

                // Exit the application
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error exiting exam mode: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void KillTaskManager()
        {
            foreach (var process in Process.GetProcessesByName("Taskmgr"))
            {
                try { process.Kill(); } catch { }
            }
        }

        private void HookKeyboard()
        {
            // Remove any existing hook first
            if (_hookID != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hookID);
                _hookID = IntPtr.Zero;
            }

            // Set up the new hook
            _hookID = SetHook(_proc);
            
            if (_hookID == IntPtr.Zero)
            {
                MessageBox.Show("Failed to set up keyboard hook. Some keyboard shortcuts may not be blocked.", 
                               "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static IntPtr SetHook(LowLevelKeyboardProc proc)
        {
            try
            {
                using (Process curProcess = Process.GetCurrentProcess())
                using (ProcessModule curModule = curProcess.MainModule)
                {
                    return SetWindowsHookEx(WH_KEYBOARD_LL, proc,
                        GetModuleHandle(curModule.ModuleName), 0);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error setting up keyboard hook: {ex.Message}", 
                               "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return IntPtr.Zero;
            }
        }

        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int vkCode = Marshal.ReadInt32(lParam);
                bool isAltDown = (GetKeyState(VK_LMENU) & 0x8000) != 0 || (GetKeyState(VK_RMENU) & 0x8000) != 0;
                bool isCtrlDown = (GetKeyState(0x11) & 0x8000) != 0; // VK_CONTROL
                bool isShiftDown = (GetKeyState(0x10) & 0x8000) != 0; // VK_SHIFT

                // Allow Ctrl+Shift+X combination
                if (isCtrlDown && isShiftDown && vkCode == 0x58) // 'X' key
                {
                    return CallNextHookEx(_hookID, nCode, wParam, lParam);
                }

                // Block Alt+Tab, Alt+Esc, Windows key, Print Screen, etc.
                if ((isAltDown && (vkCode == VK_TAB || vkCode == VK_ESCAPE)) || // Alt+Tab, Alt+Esc
                    vkCode == VK_LWIN || vkCode == VK_RWIN ||                    // Windows keys
                    vkCode == VK_SNAPSHOT)                                       // Print Screen key
                {
                    return (IntPtr)1;
                }
            }
            return CallNextHookEx(_hookID, nCode, wParam, lParam);
        }

        private IntPtr HwndHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_HOTKEY = 0x0312;
            
            if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
            {
                // Prevent Alt+Tab from showing the window switcher
                handled = true;
            }
            
            return IntPtr.Zero;
        }

        private void ExitExam_Click(object sender, RoutedEventArgs e)
        {
            ExitExamMode();
        }

        private async void StartInterviewButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Console.WriteLine("StartInterviewButton_Click started");
                Console.WriteLine($"Current window state: {this.WindowState}, IsVisible: {this.IsVisible}, Topmost: {this.Topmost}");
                
                // Show immediate feedback to user
                var startButton = sender as Button;
                if (startButton != null)
                {
                    startButton.IsEnabled = false;
                    startButton.Content = "Starting Interview...";
                    startButton.Opacity = 0.8;
                }

                Console.WriteLine("Creating CameraCaptureWindow...");
                // IMMEDIATELY show camera window first - this is the priority!
                var cameraWindow = new CameraCaptureWindow("demo@example.com", _authService);
                cameraWindow.Owner = this;
                cameraWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                cameraWindow.Show();
                cameraWindow.Activate();
                cameraWindow.Focus();
                Console.WriteLine("CameraCaptureWindow shown and activated");

                // Now do the background setup in parallel (non-blocking)
                _ = Task.Run(async () =>
                {
                    try
                    {
                        // Set up exam mode
                        examModeActive = true;
                        
                        // Hook keyboard to prevent Alt+Tab and other shortcuts
                        await Dispatcher.InvokeAsync(() => HookKeyboard());

                        // Start the background checking timer
                        await Dispatcher.InvokeAsync(() => appCheckTimer.Start());

                        // Update UI elements
                        await Dispatcher.InvokeAsync(() =>
                        {
                            // Make window topmost
                            this.Topmost = true;

                            // Show status message
                            statusMessage.Visibility = Visibility.Visible;
                            statusText.Text = "Exam mode activated. All unauthorized applications have been closed.";
                            statusText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CAF50"));

                            // Make window non-resizable and non-movable
                            this.ResizeMode = ResizeMode.NoResize;
                            this.WindowStyle = WindowStyle.None;
                            this.Topmost = true;
                            this.WindowState = WindowState.Maximized;
                            this.PreviewKeyDown += MainWindow_PreviewKeyDown;

                            // Force the window to stay on top
                            SetWindowPos(new WindowInteropHelper(this).Handle, 
                                        (IntPtr)HWND_TOPMOST, 
                                        0, 0, 0, 0, 
                                        SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);

                            // Force a UI refresh
                            this.UpdateLayout();

                            // Ensure the window is activated and focused
                            this.Activate();
                            this.Focus();
                            SetForegroundWindow(new WindowInteropHelper(this).Handle);
                        });
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Background setup error: {ex.Message}");
                    }
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Start interview error: {ex.Message}");
            }
            finally
            {
                // Restore start button
                var startButton = sender as Button;
                if (startButton != null)
                {
                    startButton.IsEnabled = true;
                    startButton.Content = "Start Interview";
                    startButton.Opacity = 1.0;
                }
            }
        }

        private void InitializeExam()
        {
            // Minimal build: just show a message
            MessageBox.Show("Exam initialization (UI panels skipped in minimal build)");
            // examModePanel.Visibility = Visibility.Visible;
            // loginPanel.Visibility = Visibility.Collapsed;
            // ... rest of your exam initialization code
        }

        private async Task StartTechnicalInterview()
        {
            try
            {
                Console.WriteLine("Starting Technical Interview...");
                
                // Hide the entire login form by hiding the StackPanel that contains it
                var loginStackPanel = this.FindName("loginStackPanel") as StackPanel;
                if (loginStackPanel != null)
                {
                    loginStackPanel.Visibility = Visibility.Collapsed;
                    Console.WriteLine("Login form hidden successfully");
                }
                else
                {
                    // Fallback: try to hide the login card directly
                    var loginButton = this.FindName("loginButton") as Button;
                    if (loginButton != null)
                    {
                        // Find the parent Border (login card) and hide it
                        var parent = VisualTreeHelper.GetParent(loginButton);
                        while (parent != null && !(parent is Border))
                        {
                            parent = VisualTreeHelper.GetParent(parent);
                        }
                        if (parent is Border loginCard)
                        {
                            loginCard.Visibility = Visibility.Collapsed;
                            Console.WriteLine("Login card hidden successfully");
                        }
                    }
                }

                // Show the technical interview interface
                var technicalInterviewContainer = this.FindName("technicalInterviewContainer") as Border;
                if (technicalInterviewContainer != null)
                {
                    technicalInterviewContainer.Visibility = Visibility.Visible;
                    Console.WriteLine("Technical interview interface shown");
                }

                // Show camera window first
                var cameraWindow = new CameraCaptureWindow(_authService.GetUserId(), _authService);
                cameraWindow.Owner = this;
                cameraWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                cameraWindow.Show();

                // Set up exam mode
                examModeActive = true;
                
                // Hook keyboard to prevent Alt+Tab and other shortcuts
                HookKeyboard();

                // Start the background checking timer
                appCheckTimer.Start();

                // Make window topmost
                this.Topmost = true;

                // Show status message
                var statusMessage = this.FindName("statusMessage") as FrameworkElement;
                var statusText = this.FindName("statusText") as TextBlock;
                if (statusMessage != null && statusText != null)
                {
                    statusMessage.Visibility = Visibility.Visible;
                    statusText.Text = "Technical Interview mode activated. All unauthorized applications have been closed.";
                    statusText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CAF50"));
                }

                // Make window non-resizable and non-movable
                this.ResizeMode = ResizeMode.NoResize;
                this.WindowStyle = WindowStyle.None;
                this.Topmost = true;
                this.WindowState = WindowState.Maximized;

                // Force the window to stay on top
                SetWindowPos(new WindowInteropHelper(this).Handle, 
                            (IntPtr)HWND_TOPMOST, 
                            0, 0, 0, 0, 
                            SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);

                // Force a UI refresh
                this.UpdateLayout();

                // Ensure the window is activated and focused
                this.Activate();
                this.Focus();
                SetForegroundWindow(new WindowInteropHelper(this).Handle);

                Console.WriteLine("Technical Interview started successfully");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error starting Technical Interview: {ex.Message}");
                MessageBox.Show($"Error starting Technical Interview: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void AdminLogin_Click(object sender, RoutedEventArgs e)
        {
            // Create a simple password dialog for admin login
            var passwordBox = new PasswordBox();
            var stackPanel = new StackPanel();
            stackPanel.Children.Add(new TextBlock { Text = "Enter admin password:", Margin = new Thickness(0, 0, 0, 10) });
            stackPanel.Children.Add(passwordBox);

            var dialog = new Window
            {
                Title = "Admin Login",
                Content = stackPanel,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Width = 300,
                Padding = new Thickness(20)
            };

            var buttonPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var loginButton = new Button { Content = "Login", Width = 80, Height = 30, Margin = new Thickness(0, 0, 10, 0) };
            var cancelButton = new Button { Content = "Cancel", Width = 80, Height = 30 };

            loginButton.Click += (s, args) =>
            {
                // TODO: Replace with actual admin password check
                if (passwordBox.Password == "admin123")
                {
                    dialog.DialogResult = true;
                    dialog.Close();
                    MessageBox.Show("Admin access granted!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                    // Handle admin access here
                }
                else
                {
                    MessageBox.Show("Invalid password!", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            };

            cancelButton.Click += (s, args) =>
            {
                dialog.DialogResult = false;
                dialog.Close();
            };

            buttonPanel.Children.Add(loginButton);
            buttonPanel.Children.Add(cancelButton);
            stackPanel.Children.Add(buttonPanel);

            dialog.ShowDialog();
        }

        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // Block common shortcuts
            if (
                (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control ||
                (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt ||
                (Keyboard.Modifiers & ModifierKeys.Windows) == ModifierKeys.Windows
            )
            {
                e.Handled = true;
            }

            // Block specific keys
            if (e.Key == Key.System || e.Key == Key.LeftAlt || e.Key == Key.RightAlt ||
                e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl ||
                e.Key == Key.LWin || e.Key == Key.RWin)
            {
                e.Handled = true;
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // Only show popup if not shutting down
            if (!Application.Current.ShutdownMode.HasFlag(ShutdownMode.OnExplicitShutdown))
            {
                if (examModeActive)
                {
                    e.Cancel = true;
                    MessageBox.Show("You cannot close the exam window during the exam.");
                }
            }
            base.OnClosing(e);
        }

        private void Window_StateChanged(object sender, EventArgs e)
        {
            if (this.WindowState == WindowState.Minimized)
                this.Close(); // <-- Remove this if present
        }



        private List<Process> GetRunningProcesses()
        {
            return GetUnauthorizedProcesses();
        }

        private void SubmitButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Show confirmation dialog
                var result = MessageBox.Show(
                    "Are you sure you want to submit your exam? This action cannot be undone.",
                    "Confirm Submission",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.Yes)
                {
                    // Stop the exam timer
                    if (examTimer != null)
                    {
                        examTimer.Stop();
                    }

                    // Create and show the score page
                    var scorePage = new ScorePage();
                    
                    // Set the score page as the main window
                    Application.Current.MainWindow = scorePage;
                    
                    // Show the score page firstp
                    scorePage.Show();
                    
                    // Then hide the current window
                    this.Hide();
                    
                    // When score page is closed, exit the application
                    scorePage.Closed += (s, args) =>
                    {
                        // Exit exam mode and close the application
                        ExitExamMode();
                    };
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Error submitting exam: {ex.Message}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void ExamTimer_Tick(object sender, EventArgs e)
        {
            // Timer tick logic will be handled in ExamPage
        }




    }

    // Stub for missing ScorePage
    public class ScorePage : Window
    {
        public ScorePage() { }
    }
}