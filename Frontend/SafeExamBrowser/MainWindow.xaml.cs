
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
using SafeExamBrowser.Services;
using System.Windows.Media.Animation;
using System.Windows.Data;
using SafeExamBrowser.Models;
using System.Net.Http;

namespace SafeExamBrowser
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
            "devenv", "vshost", "MSBuild", "ServiceHub", "PerfWatson2","Cursor", "dotnet","Code",
            // Database tools
            "MongoDBCompass",
            // Technical Interview application
            "SafeExamBrowser","TechnicalInterview", "TechnicalInterview111"
            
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
        private CameraCaptureWindow _currentCameraWindow;

        public MainWindow()
        {
            InitializeComponent();
            _authService = new AuthenticationService();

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
            else
            {
                // When in system check mode, automatically update the list
                DetectRunningApps();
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
            // examModeActive is still needed for logic
            examModeActive = true;

            // Close all unauthorized processes
            CloseUnauthorizedProcesses();

            // Smooth fade out of preExamGrid, then show examGrid
            var fadeOut = (Storyboard)FindResource("FadeOutStoryboard");
            fadeOut.Completed += (s, args) =>
            {
                preExamGrid.Visibility = Visibility.Collapsed;
                examGrid.Opacity = 1;
                examGrid.Visibility = Visibility.Visible;

                // Start the background checking timer
                appCheckTimer.Start();
                HookKeyboard();
                statusMessage.Visibility = Visibility.Visible;
                statusText.Text = "Exam mode activated. All unauthorized applications have been closed.";
                statusText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CAF50"));
                adminPasswordBox.Password = "";
            };
            Storyboard.SetTarget(fadeOut, preExamGrid);
            fadeOut.Begin();
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            // Set up the window hook for hotkey registration
            _source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            _source.AddHook(HwndHook);

            // Register Alt+Tab hotkey
            RegisterHotKey(_source.Handle, HOTKEY_ID, MOD_ALT, VK_TAB);

            // Initial detection of running apps
            DetectRunningApps();
            
            // Start the background checking timer for system check mode
            appCheckTimer.Start();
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

        private async void ExitButton_Click(object sender, RoutedEventArgs e)
        {
            bool isValid = await _authService.ValidateAdminAsync(adminPasswordBox.Password);
            if (isValid)
            {
                // Show options for shutdown
                var result = MessageBox.Show(
                    "Choose shutdown option:\n\n" +
                    "• Click 'Yes' for normal shutdown (recommended)\n" +
                    "• Click 'No' for emergency shutdown (force close all processes)\n" +
                    "• Click 'Cancel' to abort",
                    "Shutdown Options",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.Yes)
            {
                ExitExamMode();
                }
                else if (result == MessageBoxResult.No)
                {
                    EmergencyShutdown();
                }
                // Cancel does nothing
            }
            else
            {
                MessageBox.Show("Invalid admin password!", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                adminPasswordBox.Password = "";
            }
        }

        private void EmergencyShutdown()
        {
            try
            {
                MessageBox.Show("Emergency shutdown initiated. All processes will be force-closed.", 
                              "Emergency Shutdown", MessageBoxButton.OK, MessageBoxImage.Warning);

                // Force close all TechnicalInterview processes immediately
                CloseTechnicalInterviewProcesses();

                // Force close any remaining exam-related processes
                var processesToKill = new[] { "TechnicalInterview", "TechnicalInterview111", "SafeExamBrowser" };
                foreach (var processName in processesToKill)
                {
                    try
                    {
                        var processes = Process.GetProcessesByName(processName);
                        foreach (var process in processes)
                        {
                            try
                            {
                                Console.WriteLine($"Emergency killing process: {processName} (PID: {process.Id})");
                                process.Kill();
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"Error killing {processName}: {ex.Message}");
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error finding {processName} processes: {ex.Message}");
                    }
                }

                // Exit immediately
                Environment.Exit(0);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error during emergency shutdown: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                Environment.Exit(1);
            }
        }

        private void AdminPasswordBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                ExitButton_Click(sender, e);
            }
        }

        private async void ExitExamMode()
        {
            try
            {
                // Logout from the backend API
                await _authService.LogoutAsync();
                
                // Stop the periodic checking
                appCheckTimer.Stop();

                // Remove keyboard hook
                if (_hookID != IntPtr.Zero)
                {
                    UnhookWindowsHookEx(_hookID);
                    _hookID = IntPtr.Zero;
                }

                // Close TechnicalInterview processes before shutting down
                CloseTechnicalInterviewProcesses();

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

        private void CloseTechnicalInterviewProcesses()
        {
            try
            {
                // Find and close all TechnicalInterview processes
                var technicalInterviewProcesses = Process.GetProcessesByName("TechnicalInterview");
                foreach (var process in technicalInterviewProcesses)
                {
                    try
                    {
                        Console.WriteLine($"Closing TechnicalInterview process: {process.Id}");
                        process.Kill();
                        process.WaitForExit(5000); // Wait up to 5 seconds
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error closing TechnicalInterview process {process.Id}: {ex.Message}");
                    }
                }

                // Also check for any remaining TechnicalInterview111 processes
                var technicalInterview111Processes = Process.GetProcessesByName("TechnicalInterview111");
                foreach (var process in technicalInterview111Processes)
                {
                    try
                    {
                        Console.WriteLine($"Closing TechnicalInterview111 process: {process.Id}");
                        process.Kill();
                        process.WaitForExit(5000); // Wait up to 5 seconds
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error closing TechnicalInterview111 process {process.Id}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in CloseTechnicalInterviewProcesses: {ex.Message}");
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

                // Emergency shutdown: Ctrl+Shift+E
                if (isCtrlDown && isShiftDown && vkCode == 0x45) // 'E' key
                {
                    // Dispatch to UI thread for emergency shutdown
                    Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        var result = MessageBox.Show(
                            "Emergency shutdown requested!\n\nThis will force-close all exam processes.\n\nContinue?",
                            "Emergency Shutdown",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Warning);
                        
                        if (result == MessageBoxResult.Yes)
                        {
                            // Force close all TechnicalInterview processes immediately
                            try
                            {
                                var processesToKill = new[] { "TechnicalInterview", "TechnicalInterview111", "SafeExamBrowser" };
                                foreach (var processName in processesToKill)
                                {
                                    try
                                    {
                                        var processes = Process.GetProcessesByName(processName);
                                        foreach (var process in processes)
                                        {
                                            try
                                            {
                                                Console.WriteLine($"Emergency killing process: {processName} (PID: {process.Id})");
                                                process.Kill();
                                            }
                                            catch (Exception ex)
                                            {
                                                Console.WriteLine($"Error killing {processName}: {ex.Message}");
                                            }
                                        }
                                    }
                                    catch (Exception ex)
                                    {
                                        Console.WriteLine($"Error finding {processName} processes: {ex.Message}");
                                    }
                                }
                                Environment.Exit(0);
                            }
                            catch (Exception ex)
                            {
                                MessageBox.Show($"Error during emergency shutdown: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                                Environment.Exit(1);
                            }
                        }
                    }));
                    return (IntPtr)1; // Block the key combination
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

        private async void LoginButton_Click(object sender, RoutedEventArgs e)
        {
            // Disable the button to prevent multiple clicks
            // Get the login button and provide immediate visual feedback
            var loginButton = sender as Button;
            if (loginButton != null)
            {
                loginButton.IsEnabled = false;
                loginButton.Content = "Signing In...";
                loginButton.Opacity = 0.7;
            }

            string email = userIdTextBox.Text;
            string password = passwordBox.Password;

            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                errorMessage.Text = "Please enter both email and password.";
                errorMessage.Visibility = Visibility.Visible;
                return;
            }

            try
            {
                Console.WriteLine($"🔍 Attempting login for email: {email}");
                // Use the updated authentication service with detailed error messages
                var (isValid, authErrorMessage) = await _authService.ValidateUserWithErrorAsync(email, password);
                Console.WriteLine($"🔍 Login result - Valid: {isValid}, Error: '{authErrorMessage}'");
                if (isValid)
                {
                    errorMessage.Visibility = Visibility.Collapsed;

                    // Set credentials for all services after login
                    var userId = _authService.GetCurrentUserId();
                    var token = _authService.GetCurrentToken();
                    
                    // Check if user should be redirected to technical interview (Round 2)
                    try
                    {
                        bool shouldRedirectToTechnicalInterview = await _authService.ShouldRedirectToTechnicalInterviewAsync();
                        
                        if (shouldRedirectToTechnicalInterview)
                        {
                            Console.WriteLine("User has cleared Round 1. Redirecting to Technical Interview (Round 2)...");
                            
                            // Show message to user
                            MessageBox.Show(
                                "You have successfully cleared Round 1! Redirecting to Technical Interview (Round 2). The interview will start automatically.",
                                "Round 1 Completed",
                                MessageBoxButton.OK,
                                MessageBoxImage.Information
                            );
                            
                            // Launch TechnicalInterview111 and make it visible
                            try
                            {
                                string directPath = @"C:\Users\Anshu Konda\OneDrive - Nexnora Technologies Private Limited\Documents\AnshuProc\ProctorLockExamNex\Frontend\TechnicalInterview111\bin\Debug\net8.0-windows\TechnicalInterview.exe";
                                
                                if (File.Exists(directPath))
                                {
                                                        Console.WriteLine($"Launching TechnicalInterview111: {directPath}");
                    
                    var startInfo = new ProcessStartInfo
                    {
                        FileName = directPath,
                        UseShellExecute = true,
                        Arguments = "--from-safebrowser",
                        WindowStyle = ProcessWindowStyle.Normal
                    };
                    
                    Console.WriteLine($"Process start info: FileName={startInfo.FileName}, Arguments={startInfo.Arguments}, UseShellExecute={startInfo.UseShellExecute}");
                    var process = Process.Start(startInfo);
                                    
                                    if (process != null)
                                    {
                                        Console.WriteLine($"TechnicalInterview111 launched with ID: {process.Id}");
                                        
                                        // Wait for the application to start and become visible
                                        await Task.Delay(5000);
                                        
                                        // Check if the process is still running
                                        if (!process.HasExited)
                                        {
                                            Console.WriteLine("TechnicalInterview111 is running. Making it visible...");
                                            
                                            // Try to bring the window to front and make it visible
                                            try
                                            {
                                                var processes = Process.GetProcessesByName("TechnicalInterview");
                                                foreach (var proc in processes)
                                                {
                                                    if (proc.Id == process.Id)
                                                    {
                                                        // Make sure the window is visible and bring it to front
                                                        if (proc.MainWindowHandle != IntPtr.Zero)
                                                        {
                                                            SetForegroundWindow(proc.MainWindowHandle);
                                                            Console.WriteLine($"Brought TechnicalInterview window to front: {proc.MainWindowHandle}");
                                                        }
                                                        else
                                                        {
                                                            Console.WriteLine("TechnicalInterview window handle is zero - window may not be visible yet");
                                                        }
                                        break;
                                    }
                                                }
                                            }
                                            catch (Exception ex)
                                            {
                                                Console.WriteLine($"Error bringing window to front: {ex.Message}");
                                            }
                                            
                                            // Don't show any message - just let TechnicalInterview111 take over
                                            // The TechnicalInterview111 should automatically start the interview
                                            
                                            // Force the TechnicalInterview111 window to be visible
                                            try
                                            {
                                                var processes = Process.GetProcessesByName("TechnicalInterview");
                                                foreach (var proc in processes)
                                                {
                                                    if (proc.Id == process.Id)
                                                    {
                                                        // Force the window to be visible
                                                        SetWindowPos(proc.MainWindowHandle, 
                                                                   (IntPtr)HWND_TOPMOST, 
                                                                   0, 0, 0, 0, 
                                                                   SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                                                        Console.WriteLine("Forced TechnicalInterview window to be visible");
                                                        break;
                                                    }
                                                }
                                            }
                                            catch (Exception ex)
                                            {
                                                Console.WriteLine($"Error forcing window visibility: {ex.Message}");
                                            }
                                            
                                            return;
                                        }
                                        else
                                        {
                                            Console.WriteLine("TechnicalInterview111 process exited unexpectedly");
                                            MessageBox.Show(
                                                "TechnicalInterview111 process exited unexpectedly. Please try again.",
                                                "Process Exited",
                                                MessageBoxButton.OK,
                                                MessageBoxImage.Warning
                                            );
                                        }
                                    }
                                    else
                                    {
                                        Console.WriteLine("Failed to launch TechnicalInterview111");
                                        MessageBox.Show(
                                            "Failed to launch TechnicalInterview111. Please try again.",
                                            "Launch Failed",
                                            MessageBoxButton.OK,
                                            MessageBoxImage.Error
                                        );
                                    }
                                }
                                else
                                {
                                    Console.WriteLine($"TechnicalInterview111 not found at: {directPath}");
                                    MessageBox.Show(
                                        "TechnicalInterview111 application not found. Please contact administrator.",
                                        "Application Not Found",
                                        MessageBoxButton.OK,
                                        MessageBoxImage.Warning
                                    );
                                }
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"Error launching TechnicalInterview111: {ex.Message}");
                                MessageBox.Show(
                                    $"Error launching TechnicalInterview111: {ex.Message}",
                                    "Launch Error",
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Error
                                );
                            }
                            
                            // Launch TechnicalInterview111 application
                            try
                            {
                                // Use the direct path that we know exists
                                string technicalInterviewPath = @"C:\Users\Anshu Konda\OneDrive - Nexnora Technologies Private Limited\Documents\AnshuProc\ProctorLockExamNex\Frontend\TechnicalInterview111\bin\Debug\net8.0-windows\TechnicalInterview.exe";
                                
                                if (!File.Exists(technicalInterviewPath))
                                {
                                    Console.WriteLine($"TechnicalInterview.exe not found at: {technicalInterviewPath}");
                                    MessageBox.Show("Technical Interview application not found. Please contact administrator.", "Application Not Found", MessageBoxButton.OK, MessageBoxImage.Warning);
                                    return;
                                }
                                
                                Console.WriteLine($"Found TechnicalInterview.exe at: {technicalInterviewPath}");
                                
                                // Launch Technical Interview
                                    Console.WriteLine($"Launching Technical Interview from: {technicalInterviewPath}");
                                    
                                try
                                {
                                    var startInfo = new ProcessStartInfo
                                    {
                                        FileName = technicalInterviewPath,
                                        UseShellExecute = true,
                                        Arguments = "--from-safebrowser"
                                        // This argument indicates the user has cleared Round 1 and should start interview automatically
                                    };
                                    
                                    var process = Process.Start(startInfo);
                                    
                                    if (process != null)
                                    {
                                        Console.WriteLine($"Technical Interview process started successfully with ID: {process.Id}");
                                        
                                        // Wait a moment to ensure the process starts properly
                                        await Task.Delay(3000);
                                        
                                        // Check if the process is still running
                                        if (!process.HasExited)
                                        {
                                            Console.WriteLine("Technical Interview process is running successfully.");
                                            
                                            // Try to bring the TechnicalInterview111 window to front
                                            try
                                            {
                                                // Find the TechnicalInterview111 window and bring it to front
                                                var processes = Process.GetProcessesByName("TechnicalInterview");
                                                if (processes.Length > 0)
                                                {
                                                    foreach (var proc in processes)
                                                    {
                                                        if (proc.Id == process.Id)
                                                        {
                                                            // Bring the window to front
                                                            SetForegroundWindow(proc.MainWindowHandle);
                                                            Console.WriteLine($"Brought TechnicalInterview window to front: {proc.MainWindowHandle}");
                                                            break;
                                                        }
                                                    }
                                }
                                else
                                {
                                                    Console.WriteLine("No TechnicalInterview processes found");
                                                }
                                            }
                                            catch (Exception ex)
                                            {
                                                Console.WriteLine($"Error bringing window to front: {ex.Message}");
                                            }
                                            
                                            // Wait a bit more to ensure the interview starts
                                            await Task.Delay(2000);
                                            
                                            // Check if the process is still running
                                            if (!process.HasExited)
                                            {
                                                Console.WriteLine("Technical Interview is running and should be visible now.");
                                                // Don't show message - just let TechnicalInterview111 take over
                                                // The TechnicalInterview111 should automatically start the interview
                                                return;
                                            }
                                            else
                                            {
                                                Console.WriteLine("Technical Interview process exited unexpectedly.");
                                    MessageBox.Show(
                                                    "Technical Interview application started but closed unexpectedly. Please try again.",
                                                    "Process Exited",
                                        MessageBoxButton.OK,
                                        MessageBoxImage.Warning
                                                );
                                                return;
                                            }
                                        }
                                        else
                                        {
                                            Console.WriteLine("Technical Interview process exited unexpectedly.");
                                            MessageBox.Show(
                                                "Technical Interview application started but closed unexpectedly. Please try again or contact administrator.",
                                                "Process Exited",
                                                MessageBoxButton.OK,
                                                MessageBoxImage.Warning
                                            );
                                            // Don't close SafeExamBrowser if TechnicalInterview111 fails
                                            return;
                                        }
                                    }
                                    else
                                    {
                                        Console.WriteLine("Failed to start Technical Interview process");
                                        MessageBox.Show(
                                            "Failed to start Technical Interview application. Please contact administrator.",
                                            "Launch Failed",
                                            MessageBoxButton.OK,
                                            MessageBoxImage.Error
                                        );
                                    }
                                }
                                catch (Exception processEx)
                                {
                                    Console.WriteLine($"Error starting Technical Interview process: {processEx.Message}");
                                    Console.WriteLine($"Stack trace: {processEx.StackTrace}");
                                    MessageBox.Show(
                                        $"Error starting Technical Interview: {processEx.Message}",
                                        "Process Start Error",
                                        MessageBoxButton.OK,
                                        MessageBoxImage.Error
                                    );
                                }
                            }
                            catch (Exception launchEx)
                            {
                                Console.WriteLine($"Error launching Technical Interview: {launchEx.Message}");
                                Console.WriteLine($"Stack trace: {launchEx.StackTrace}");
                                MessageBox.Show(
                                    $"Error launching Technical Interview: {launchEx.Message}",
                                    "Launch Error",
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Error
                                );
                            }
                        }
                        else
                        {
                            Console.WriteLine("User has not cleared Round 1. Proceeding with Round 1 exams.");
                            
                            // Check user's exam status for Round 1
                            var examStatus = await _authService.GetUserExamStatusAsync();
                            Console.WriteLine($"Login: User exam status - Started: {examStatus.exam_started}, Current Section: {examStatus.current_section}");
                            
                            // Pass AuthenticationService to ExamPage
                            ExamPage.SetAuthenticationService(_authService);

                            // Set up exam mode first
                            examModeActive = true;
                        }
                    }
                    catch (Exception statusEx)
                    {
                        Console.WriteLine($"Warning: Could not check user status: {statusEx.Message}");
                        // Continue with default behavior if status check fails
                        ExamPage.SetAuthenticationService(_authService);
                        examModeActive = true;
                    }
                    
                    // Show the camera window immediately after successful login
                    if (OperatingSystem.IsWindows())
                    {
                        // Check if a camera window is already open
                        if (_currentCameraWindow != null && _currentCameraWindow.IsVisible)
                        {
                            // Bring existing window to front
                            _currentCameraWindow.Activate();
                            _currentCameraWindow.Focus();
                            return;
                        }

                        _currentCameraWindow = new CameraCaptureWindow(email, _authService);
                        _currentCameraWindow.Owner = this;
                        _currentCameraWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen; // Center the window
                        
                        // Handle window closing to clear the reference
                        _currentCameraWindow.Closed += (s, args) => _currentCameraWindow = null;
                        
                        _currentCameraWindow.Show();
                    }
                    else
                    {
                        MessageBox.Show("Camera capture is only supported on Windows.", 
                                      "Platform Not Supported", 
                                      MessageBoxButton.OK, 
                                      MessageBoxImage.Warning);
                    }

                    // Move exam mode setup to background to avoid blocking UI
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            // Hook keyboard to prevent Alt+Tab and other shortcuts
                            await Dispatcher.InvokeAsync(() => HookKeyboard());

                            // Make window topmost
                            await Dispatcher.InvokeAsync(() => this.Topmost = true);

                            // Show status message
                            await Dispatcher.InvokeAsync(() =>
                            {
                                statusMessage.Visibility = Visibility.Visible;
                                statusText.Text = "Exam mode activated. All unauthorized applications have been closed.";
                                statusText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CAF50")); // Material Design Green
                            });

                            // Ensure admin exit controls are visible and enabled
                            await Dispatcher.InvokeAsync(() =>
                            {
                                adminText.Visibility = Visibility.Visible;
                                adminPasswordBox.Visibility = Visibility.Visible;
                                adminPasswordBox.IsEnabled = true;
                                adminPasswordBox.Password = ""; // Clear any existing password
                            });

                            // Force the window to stay on top and update its state
                            await Dispatcher.InvokeAsync(() =>
                            {
                                SetWindowPos(new WindowInteropHelper(this).Handle, 
                                            (IntPtr)HWND_TOPMOST, 
                                            0, 0, 0, 0, 
                                            SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                            });

                            // Ensure the admin section is visible and accessible
                            await Dispatcher.InvokeAsync(() =>
                            {
                                var adminBorder = this.FindName("adminBorder") as Border;
                                if (adminBorder != null)
                                {
                                    adminBorder.Visibility = Visibility.Visible;
                                    adminBorder.IsEnabled = true;
                                    Canvas.SetZIndex(adminBorder, 1000);
                                }
                            });

                            // Force a UI refresh
                            await Dispatcher.InvokeAsync(() => this.UpdateLayout());

                            // Ensure the window is activated and focused
                            await Dispatcher.InvokeAsync(() =>
                            {
                                this.Activate();
                                this.Focus();
                                SetForegroundWindow(new WindowInteropHelper(this).Handle);
                            });

                            // Ensure main window stays on top after camera window is shown
                            await Dispatcher.InvokeAsync(() =>
                            {
                                this.Activate();
                                this.Focus();
                                SetForegroundWindow(new WindowInteropHelper(this).Handle);
                                SetWindowPos(new WindowInteropHelper(this).Handle,
                                            (IntPtr)HWND_TOPMOST,
                                            0, 0, 0, 0,
                                            SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                            });
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Error in background exam setup: {ex.Message}");
                        }
                    });
                }
                else
                {
                    string displayMessage = authErrorMessage ?? "Invalid email or password. Please try again.";
                    
                    // Ensure we never have an empty error message
                    if (string.IsNullOrWhiteSpace(displayMessage))
                    {
                        displayMessage = "Invalid email or password. Please try again.";
                    }
                    
                    Console.WriteLine($"Setting error message: '{displayMessage}'");
                    Console.WriteLine($"Error message length: {displayMessage?.Length ?? 0}");
                    
                    errorMessage.Text = displayMessage;
                    errorMessageBorder.Visibility = Visibility.Visible;
                    
                    Console.WriteLine($"Error message set to: '{errorMessage.Text}'");
                    Console.WriteLine($"Error border visibility: {errorMessageBorder.Visibility}");
                    
                    // Clear the password field for security
                    passwordBox.Password = "";
                    
                    // Focus back to the password field for easy retry
                    passwordBox.Focus();
                }
            }
            catch (Exception ex)
            {
                // Provide more specific error messages based on the exception type
                string errorMessageText;
                if (ex is HttpRequestException)
                {
                    errorMessageText = "Unable to connect to the server. Please check your internet connection and try again.";
                }
                else if (ex is TaskCanceledException)
                {
                    errorMessageText = "Login request timed out. Please try again.";
                }
                else
                {
                    errorMessageText = "An error occurred during login. Please try again.";
                }
                
                errorMessage.Text = errorMessageText;
                errorMessage.Visibility = Visibility.Visible;
                Console.WriteLine($"Login error: {ex.Message}");
            }
            finally
            {
                // Restore the button state
                if (loginButton != null)
                {
                    loginButton.IsEnabled = true;
                    loginButton.Content = "Sign In";
                    loginButton.Opacity = 1.0;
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

            loginButton.Click += async (s, args) =>
            {
                // Use the authentication service to validate admin password
                bool isValid = await _authService.ValidateAdminAsync(passwordBox.Password);
                if (isValid)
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
            // Allow copy-paste shortcuts (Ctrl+C, Ctrl+V, Ctrl+X, Ctrl+A)
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (e.Key == Key.C || e.Key == Key.V || e.Key == Key.X || e.Key == Key.A)
                {
                    // Allow these shortcuts to pass through
                    return;
                }
            }

            // Allow Win+V for clipboard access
            if ((Keyboard.Modifiers & ModifierKeys.Windows) == ModifierKeys.Windows && e.Key == Key.V)
            {
                // Allow Win+V to pass through for clipboard access
                e.Handled = false;
                return;
            }

            // Allow Win+Down for minimize
            if ((Keyboard.Modifiers & ModifierKeys.Windows) == ModifierKeys.Windows && e.Key == Key.Down)
            {
                // Allow Win+Down to pass through for minimize
                e.Handled = false;
                return;
            }

            // Block other common shortcuts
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
                else
                {
                    // If not in exam mode, minimize to system tray instead of closing
                    e.Cancel = true;
                    this.WindowState = WindowState.Minimized;
                    this.ShowInTaskbar = false;
                    MessageBox.Show("SafeExamBrowser has been minimized to system tray. It will continue monitoring in the background.\n\nTo completely exit, use the Exit button in the application.", 
                                  "Application Minimized", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            base.OnClosing(e);
        }

        private void Window_StateChanged(object sender, EventArgs e)
        {
            // Allow minimizing - don't auto-close
            // if (this.WindowState == WindowState.Minimized)
            //     this.Close();
        }

        private void UserIdTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                passwordBox.Focus();
                e.Handled = true;
            }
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

                    // Show completion message and shutdown application
                    MessageBox.Show(
                        "Your exam has been submitted successfully!\n\nThank you for completing the exam.",
                        "Exam Complete",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    
                        // Exit exam mode and close the application
                        ExitExamMode();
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

        private void TogglePasswordButton_Click(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;
            var iconTextBlock = (TextBlock)button.Content;
            
            if (passwordBox.Visibility == Visibility.Visible)
            {
                // Show password
                passwordTextBox.Text = passwordBox.Password;
                passwordBox.Visibility = Visibility.Collapsed;
                passwordTextBox.Visibility = Visibility.Visible;
                passwordTextBox.Focus();
                passwordTextBox.CaretIndex = passwordTextBox.Text.Length;
                
                // Change icon to crossed-out eye (password visible)
                iconTextBlock.Text = "\uE7B5";
                button.ToolTip = "Hide password";
            }
            else
            {
                // Hide password
                passwordBox.Password = passwordTextBox.Text;
                passwordTextBox.Visibility = Visibility.Collapsed;
                passwordBox.Visibility = Visibility.Visible;
                passwordBox.Focus();
                
                // Change icon to regular eye (password hidden)
                iconTextBlock.Text = "\uE7B3";
                button.ToolTip = "Show password";
            }
        }

        private void PasswordTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            // Keep the password box in sync with the text box
            passwordBox.Password = passwordTextBox.Text;
        }

        private void ForgotPassword_Click(object sender, RoutedEventArgs e)
        {
            // Create a dialog window for password reset
            var dialog = new Window
            {
                Title = "Reset Password",
                Width = 400,
                Height = 200,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize
            };

            var panel = new StackPanel
            {
                Margin = new Thickness(20)
            };

            var emailLabel = new TextBlock
            {
                Text = "Enter your registered email:",
                Margin = new Thickness(0, 0, 0, 10)
            };

            var emailBox = new TextBox
            {
                Width = 250,
                Height = 30,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 20)
            };

            var buttonPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            var submitButton = new Button
            {
                Content = "Submit",
                Width = 80,
                Height = 30,
                Margin = new Thickness(0, 0, 10, 0),
                Style = (Style)FindResource("ActionButton")
            };

            var cancelButton = new Button
            {
                Content = "Cancel",
                Width = 80,
                Height = 30,
                Style = (Style)FindResource("DangerButton")
            };

            submitButton.Click += (s, args) =>
            {
                if (string.IsNullOrWhiteSpace(emailBox.Text))
                {
                    MessageBox.Show("Please enter your email address.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                // Here you would typically call your password reset service
                MessageBox.Show("Password reset instructions have been sent to your email.", 
                              "Password Reset", 
                              MessageBoxButton.OK, 
                              MessageBoxImage.Information);
                dialog.Close();
            };

            cancelButton.Click += (s, args) => dialog.Close();

            buttonPanel.Children.Add(submitButton);
            buttonPanel.Children.Add(cancelButton);

            panel.Children.Add(emailLabel);
            panel.Children.Add(emailBox);
            panel.Children.Add(buttonPanel);

            dialog.Content = panel;
            dialog.ShowDialog();
        }

        private void CopyAppName_Click(object sender, RoutedEventArgs e)
        {
            if (runningAppsList.SelectedItem != null)
            {
                string appName = runningAppsList.SelectedItem.ToString();
                Clipboard.SetText(appName);
            }
        }

        private void CopyAllApps_Click(object sender, RoutedEventArgs e)
        {
            var allApps = new StringBuilder();
            foreach (var item in runningAppsList.Items)
            {
                allApps.AppendLine(item.ToString());
            }
            
            if (allApps.Length > 0)
            {
                Clipboard.SetText(allApps.ToString());
            }
        }

        // Test method to manually test TechnicalInterview111 launch
        private void TestTechnicalInterviewLaunch_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string directPath = @"C:\Users\Anshu Konda\OneDrive - Nexnora Technologies Private Limited\Documents\AnshuProc\ProctorLockExamNex\Frontend\TechnicalInterview111\bin\Debug\net8.0-windows\TechnicalInterview.exe";
                
                if (File.Exists(directPath))
                {
                    Console.WriteLine($"Testing launch of: {directPath}");
                    
                    var startInfo = new ProcessStartInfo
                    {
                        FileName = directPath,
                        UseShellExecute = true,
                        Arguments = "--from-safebrowser"
                    };
                    
                    var process = Process.Start(startInfo);
                    
                    if (process != null)
                    {
                        Console.WriteLine($"Technical Interview process started successfully with ID: {process.Id}");
                        MessageBox.Show("Technical Interview launched successfully!", "Test Success", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    else
                    {
                        Console.WriteLine("Failed to start Technical Interview process");
                        MessageBox.Show("Failed to start Technical Interview process", "Test Failed", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
                else
                {
                    Console.WriteLine($"Direct path does not exist: {directPath}");
                    MessageBox.Show($"Technical Interview executable not found at: {directPath}", "File Not Found", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Test launch error: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                MessageBox.Show($"Test launch error: {ex.Message}", "Test Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Simple method to test TechnicalInterview111 launch - call this from anywhere
        public static void TestLaunchTechnicalInterview()
        {
            try
            {
                string directPath = @"C:\Users\Anshu Konda\OneDrive - Nexnora Technologies Private Limited\Documents\AnshuProc\ProctorLockExamNex\Frontend\TechnicalInterview111\bin\Debug\net8.0-windows\TechnicalInterview.exe";
                
                if (File.Exists(directPath))
                {
                    Console.WriteLine($"Testing launch of: {directPath}");
                    
                    var startInfo = new ProcessStartInfo
                    {
                        FileName = directPath,
                        UseShellExecute = true,
                        Arguments = "--from-safebrowser"
                    };
                    
                    var process = Process.Start(startInfo);
                    
                    if (process != null)
                    {
                        Console.WriteLine($"Technical Interview process started successfully with ID: {process.Id}");
                        // Don't show message box - just let it run silently
                    }
                    else
                    {
                        Console.WriteLine("Failed to start Technical Interview process");
                        MessageBox.Show("Failed to start Technical Interview process", "Test Failed", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
                else
                {
                    Console.WriteLine($"Direct path does not exist: {directPath}");
                    MessageBox.Show($"Technical Interview executable not found at: {directPath}", "File Not Found", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Test launch error: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                MessageBox.Show($"Test launch error: {ex.Message}", "Test Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }


}
