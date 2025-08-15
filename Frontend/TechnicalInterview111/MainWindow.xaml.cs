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

        // Process whitelist - REMOVED: System check now handled by SafeExamBrowser

        // Background periodic checking
        private DispatcherTimer examTimer;
        private bool examModeActive = false;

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

        // AuthenticationService removed - now handled by SafeExamBrowser

        public MainWindow()
        {
            InitializeComponent();
            // AuthenticationService initialization removed - now handled by SafeExamBrowser

            // Initialize exam timer
            examTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            examTimer.Tick += ExamTimer_Tick;

            // this.Closing += (s, e) => cameraControl.StopCamera();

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

            // Validate launch token and proceed accordingly
            if (!ValidateLaunchToken())
            {
                Console.WriteLine("Invalid launch token. Application will shutdown.");
                Application.Current.Shutdown();
                return;
            }

            // Extract username from command line arguments
            string username = ExtractUsernameFromArgs();
            
            if (string.IsNullOrEmpty(username))
            {
                Console.WriteLine("No username provided. Application will shutdown.");
                Application.Current.Shutdown();
                return;
            }

            Console.WriteLine($"Technical Interview launched with username: {username}");
            
            // Show exam interface immediately (system check handled by SafeExamBrowser)
            examGrid.Visibility = Visibility.Visible;
            HookKeyboard(); // Retain security features
            
            // Go directly to instruction page (authentication already handled by SafeExamBrowser)
            await StartFromInstructionPageAsync(username);
        }

        private void MainWindow_SourceInitialized(object sender, EventArgs e)
        {
            // Get the window handle
            IntPtr handle = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle)?.AddHook(WindowProc);
        }

        /// <summary>
        /// Validates that the application was launched with proper tokens from SafeExamBrowser
        /// </summary>
        /// <returns>True if launch token is valid, false otherwise</returns>
        private bool ValidateLaunchToken()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                
                // Check for required flags
                bool hasFromSafeExamBrowser = args.Contains("--from-safebrowser");
                bool hasStartInstruction = args.Contains("--start-instruction");
                bool hasUsername = args.Contains("--username");
                
                if (!hasFromSafeExamBrowser || !hasStartInstruction || !hasUsername)
                {
                    Console.WriteLine($"Invalid launch arguments. Required: --from-safebrowser --start-instruction --username");
                    Console.WriteLine($"Received: {string.Join(" ", args)}");
                    return false;
                }
                
                Console.WriteLine("Launch token validation successful.");
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error validating launch token: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Extracts username from command line arguments
        /// </summary>
        /// <returns>Username if found, null otherwise</returns>
        private string ExtractUsernameFromArgs()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                
                for (int i = 0; i < args.Length - 1; i++)
                {
                    if (args[i] == "--username" && i + 1 < args.Length)
                    {
                        string username = args[i + 1];
                        Console.WriteLine($"Extracted username: {username}");
                        return username;
                    }
                }
                
                Console.WriteLine("Username not found in command line arguments");
                return null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error extracting username: {ex.Message}");
                return null;
            }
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

        private async Task StartFromInstructionPageAsync(string username)
        {
            try
            {
                Console.WriteLine("Starting Technical Interview from instruction page...");
                
                // Set exam mode active
                examModeActive = true;
                
                // Hook keyboard for security
                HookKeyboard();
                
                // Show status message
                statusMessage.Visibility = Visibility.Visible;
                statusText.Text = "Technical Interview mode activated. Starting instruction page...";
                statusText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CAF50"));
                
                // Wait a moment for UI to update
                await Task.Delay(1000);
                
                // Launch the instruction page with a flag to indicate it was launched from SafeExamBrowser
                var instructionPage = new InstructionPage(username);
                instructionPage.Owner = this;
                instructionPage.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                
                // Set a flag to indicate this was launched from SafeExamBrowser
                // This will prevent the instruction page from starting its own interview flow
                instructionPage.Tag = "launched-from-safebrowser";
                
                // Handle instruction page closing to start the actual interview
                instructionPage.Closed += async (s, args) =>
                {
                    // Start the actual interview when instruction page is closed
                    await StartActualInterview();
                };
                
                instructionPage.Show();
                
                // Hide the main window
                this.WindowState = WindowState.Minimized;
                this.ShowInTaskbar = false;
                
                Console.WriteLine("Instruction page launched successfully.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error starting from instruction page: {ex.Message}");
                MessageBox.Show($"Error starting instruction page: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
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

            // Note: App check timer removed - now handled globally by SafeExamBrowser

            // Unregister the hotkey when the window is closing
            if (_source != null)
            {
                UnregisterHotKey(_source.Handle, HOTKEY_ID);
            }
        }

        // System check functionality - REMOVED: Now handled globally by SafeExamBrowser

        // StartExam_Click - REMOVED: No longer needed (authentication handled by SafeExamBrowser)

        // ShowLoginInterface - REMOVED: No longer needed

        // LoginButton_Click - REMOVED: Now handled by SafeExamBrowser

        // ShowLoginError - REMOVED: No longer needed

        // ShowCameraCaptureOverlay - REMOVED: Now handled by SafeExamBrowser

        // InitializeCameraPreview - REMOVED: Now handled by SafeExamBrowser

        // CapturePhotoButton_Click - REMOVED: Now handled by SafeExamBrowser

        // CancelCaptureButton_Click - REMOVED: Now handled by SafeExamBrowser

        // CheckUserStatusAndProceed - REMOVED: Now handled by SafeExamBrowser

        // ShowRound1NotCompletedMessage - REMOVED: Now handled by SafeExamBrowser

        // LaunchRound1 - REMOVED: Now handled by SafeExamBrowser

        // CheckIfUserPassedRound1 - REMOVED: Now handled by SafeExamBrowser

        // ShowRound1PassedConfirmation - REMOVED: Now handled by SafeExamBrowser

        // This method is no longer needed since we go directly to StartActualInterview
        // private void ShowTechnicalInterviewInterface()
        // {
        //     // Hide login and camera overlay
        //     loginStackPanel.Visibility = Visibility.Collapsed;
        //     cameraOverlay.Visibility = Visibility.Collapsed;
        //     
        //     // Show technical interview interface
        //     // interviewStackPanel.Visibility = Visibility.Visible;
        //     
        //     // Update status message
        //     statusText.Text = "Technical Interview interface ready. You can now start the interview.";
        //     statusText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CAF50")); // Green
        //     
        //     // Bring the main window back to front
        //     this.WindowState = WindowState.Normal;
        //     this.ShowInTaskbar = true;
        //     this.Activate();
        //     this.Focus();
        // }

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

        private void ExitExamMode()
        {
            try
            {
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

                // Start the technical interview flow
                await StartTechnicalInterviewFlow();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Start interview error: {ex.Message}");
                MessageBox.Show($"Error starting interview: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            // finally
            // {
            //     // Restore start button
            //     var startButton = sender as Button;
            //     if (startButton != null)
            //     {
            //         startButton.IsEnabled = true;
            //         startButton.Content = "Start Interview";
            //         startButton.Opacity = 1.0;
            //     }
            // }
        }

        private async Task StartTechnicalInterviewFlow()
        {
            try
            {
                // Start the actual interview directly (instruction page already shown when launched from SafeExamBrowser)
                await StartActualInterview();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Technical interview flow error: {ex.Message}");
                throw;
            }
        }

        private async Task ShowInstructionPage()
        {
            // Create and show instruction window
            var instructionWindow = new TechnicalInterviewInstructionWindow();
            instructionWindow.Owner = this;
            instructionWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            
            // Show the instruction window and wait for it to close
            instructionWindow.ShowDialog();
        }

        // private async Task ShowVoiceCheckPage()
        // {
        //     // Create and show voice check window
        //     var voiceCheckWindow = new VoiceCheckWindow();
        //     voiceCheckWindow.Owner = this;
        //     voiceCheckWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            
        //     // Show the voice check window and wait for it to close
        //     voiceCheckWindow.ShowDialog();
        // }

        private async Task StartActualInterview()
        {
                Console.WriteLine("Creating CameraCaptureWindow...");
            // Show camera window for the actual interview
            // Use username from command line arguments since authentication is handled by SafeExamBrowser
            string username = ExtractUsernameFromArgs();
            var cameraWindow = new CameraCaptureWindow(username, null); // No auth service needed
                cameraWindow.Owner = this;
                cameraWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                cameraWindow.Show();
                cameraWindow.Activate();
                cameraWindow.Focus();
                Console.WriteLine("CameraCaptureWindow shown and activated");

                        // Set up exam mode
                        examModeActive = true;
                        
                                                // Hook keyboard to prevent Alt+Tab and other shortcuts
                        HookKeyboard();

                        // Background checking now handled by SafeExamBrowser

                        // Update UI elements
                            this.Topmost = true;

                            // Show status message
                            statusMessage.Visibility = Visibility.Visible;
            statusText.Text = "Technical Interview mode activated. All unauthorized applications have been closed.";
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
        }

        private void InitializeExam()
        {
            // Minimal build: just show a message
            MessageBox.Show("Exam initialization (UI panels skipped in minimal build)");
            // examModePanel.Visibility = Visibility.Visible;
            // loginPanel.Visibility = Visibility.Collapsed;
            // ... rest of your exam initialization code
        }

        // StartTechnicalInterview - REMOVED: No longer needed (authentication handled by SafeExamBrowser)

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



        // GetRunningProcesses - REMOVED: System check now handled by SafeExamBrowser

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