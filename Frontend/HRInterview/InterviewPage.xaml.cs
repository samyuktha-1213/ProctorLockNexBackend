using System;
using System.Windows;
using System.Windows.Threading;
using AForge.Video;
using AForge.Video.DirectShow;
using System.Drawing;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using NAudio.Wave;
using NAudio.Lame;
using System.IO;
using System.Collections.Generic;
using System.Windows.Controls;
using HRInterview.Services;
using HRInterview.Config;
using System.Diagnostics;
using System.Windows.Input;

namespace HRInterview
{
    [SupportedOSPlatform("windows")]
    public partial class InterviewPage : Window
    {
        private readonly string username;
        private FilterInfoCollection videoDevices;
        private VideoCaptureDevice videoSource;
        private DispatcherTimer timer;
        private TimeSpan remainingTime;
        private const int INTERVIEW_DURATION_MINUTES = 2;

        // Audio recording components
        private WaveInEvent waveIn;
        private MemoryStream mp3Stream;
        private LameMP3FileWriter mp3Writer;
        private bool isRecording;
        private DispatcherTimer recordingTimer;
        private int currentRecordingSeconds;
        private const int RECORDING_DURATION_SECONDS = 60;

        // Questions
        private List<string> questions;
        private int currentQuestionIndex;

        // Services
        private readonly SupabaseService _supabaseService;
        private readonly MongoDBService _mongoDBService;

        // Keyboard hook for Alt+Tab blocking
        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
        private static IntPtr _hookID = IntPtr.Zero;
        private static LowLevelKeyboardProc _proc = HookCallback;
        private HwndSource _source;

        // Focus timer to ensure window stays on top
        private DispatcherTimer focusTimer;

        // Constants for keyboard hooking
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int VK_TAB = 0x09;
        private const int VK_ESCAPE = 0x1B;
        private const int VK_LWIN = 0x5B;
        private const int VK_RWIN = 0x5C;
        private const int VK_LMENU = 0xA4;
        private const int VK_RMENU = 0xA5;

        // DllImport statements for keyboard hooking
        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        private static extern short GetKeyState(int nVirtKey);

        // Add at the top of the class
        private bool isAdminExiting = false;

        public InterviewPage(string username)
        {
            InitializeComponent();
            this.username = username;

            // Initialize services
            _mongoDBService = new MongoDBService();
            _supabaseService = new SupabaseService(new SupabaseSettings
            {
                Url = "https://hbouwugqybqjqedwrfkt.supabase.co",
                Key = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiJzdXBhYmFzZSIsInJlZiI6Imhib3V3dWdxeWJxanFlZHdyZmt0Iiwicm9sZSI6ImFub24iLCJpYXQiOjE3NDc4MDQzODMsImV4cCI6MjA2MzM4MDM4M30._Ea3JcWudg_x0H1CfcJeNNu6NnTpihoQJ5UefDZlbUI",
                BucketName = "hr-interview-recordings"
            });

            // Initialize timer
            remainingTime = TimeSpan.FromMinutes(INTERVIEW_DURATION_MINUTES);
            timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromSeconds(1);
            timer.Tick += Timer_Tick;

            // Initialize recording timer
            recordingTimer = new DispatcherTimer();
            recordingTimer.Interval = TimeSpan.FromSeconds(1);
            recordingTimer.Tick += RecordingTimer_Tick;

            // Initialize focus timer to ensure window stays on top
            focusTimer = new DispatcherTimer();
            focusTimer.Interval = TimeSpan.FromMilliseconds(100); // Check every 100ms
            focusTimer.Tick += FocusTimer_Tick;

            // Initialize questions
            InitializeQuestions();

            // Set up window properties
            this.Loaded += InterviewPage_Loaded;
            this.Closing += InterviewPage_Closing;
            this.KeyDown += InterviewPage_KeyDown;
            this.Topmost = true;
        }

        private void InitializeQuestions()
        {
            // TODO: These will be replaced with questions from the backend
            questions = new List<string>
            {
                "Tell me about yourself.",
                "What are your greatest strengths and areas for improvement?",
                "Describe a challenging situation you've faced at work and how you handled it.",
                "How do you handle conflict or difficult conversations with colleagues?",
                "Where do you see yourself in five years professionally?"
            };
            currentQuestionIndex = 0;
            UpdateQuestionDisplay();
        }

        private void UpdateQuestionDisplay()
        {
            if (currentQuestionIndex < questions.Count)
            {
                questionText.Text = questions[currentQuestionIndex];
                questionNumberText.Text = $"{currentQuestionIndex + 1} of {questions.Count}";
                startRecordingButton.IsEnabled = true;
                recordingStatusText.Text = "Ready to record";
                
                // Reset progress bar and time text for new question
                recordingProgress.Value = 0;
                recordingTimeText.Text = "0:00 / 1:00";
            }
            else
            {
                questionText.Text = "Interview Complete!";
                questionNumberText.Text = $"{questions.Count} of {questions.Count}";
                startRecordingButton.IsEnabled = false;
                recordingStatusText.Text = "Interview finished";
                EndInterview();
            }
        }

        private void StartRecording_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Initialize audio capture
                waveIn = new WaveInEvent();
                waveIn.WaveFormat = new WaveFormat(44100, 1); // 44.1kHz, mono
                waveIn.DataAvailable += WaveIn_DataAvailable;
                waveIn.RecordingStopped += WaveIn_RecordingStopped;

                // Initialize MP3 recording
                mp3Stream = new MemoryStream();
                mp3Writer = new LameMP3FileWriter(mp3Stream, waveIn.WaveFormat, 128);

                // Start recording
                waveIn.StartRecording();
                isRecording = true;

                // Update UI
                startRecordingButton.IsEnabled = false;
                startRecordingButton.Content = "Recording...";
                statusText.Text = "Recording in progress...";
                recordingStatusText.Text = "Recording...";
                currentRecordingSeconds = 0;
                recordingProgress.Value = 0;
                recordingTimeText.Text = "0:00 / 1:00";

                // Start the recording timer
                recordingTimer.Start();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error starting recording: {ex.Message}", "Recording Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void RecordingTimer_Tick(object sender, EventArgs e)
        {
            currentRecordingSeconds++;
            recordingProgress.Value = currentRecordingSeconds;
            recordingTimeText.Text = $"{currentRecordingSeconds / 60}:{currentRecordingSeconds % 60:D2} / 1:00";

            if (currentRecordingSeconds >= RECORDING_DURATION_SECONDS)
            {
                recordingTimer.Stop();
                StopRecording();
                MoveToNextQuestion();
            }
        }

        private void StopRecording()
        {
            if (isRecording)
            {
                isRecording = false;
                waveIn?.StopRecording();
                
                // Update UI - Reset button to proper XAML structure
                startRecordingButton.Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children = 
                    {
                        new TextBlock 
                        { 
                            Text = "\uE720", 
                            FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
                            FontSize = 24, 
                            Foreground = System.Windows.Media.Brushes.White,
                            Margin = new Thickness(0, 0, 8, 0)
                        },
                        new TextBlock 
                        { 
                            Text = "Start Recording", 
                            Foreground = System.Windows.Media.Brushes.White, 
                            FontSize = 18
                        }
                    }
                };
                statusText.Text = "Processing recording...";
                recordingStatusText.Text = "Processing...";
            }
        }

        private void MoveToNextQuestion()
        {
            currentQuestionIndex++;
            UpdateQuestionDisplay();
        }

        private void WaveIn_DataAvailable(object sender, WaveInEventArgs e)
        {
            if (mp3Writer != null && isRecording)
            {
                try
                {
                    mp3Writer.Write(e.Buffer, 0, e.BytesRecorded);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error writing audio data: {ex.Message}", "Data Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private async void WaveIn_RecordingStopped(object sender, StoppedEventArgs e)
        {
            try
            {
                if (mp3Writer != null)
                {
                    // Flush and close the MP3 writer
                    mp3Writer.Flush();
                    mp3Writer.Dispose();
                    mp3Writer = null;

                    // Get the MP3 bytes
                    byte[] mp3Bytes = mp3Stream.ToArray();
                    mp3Stream.Dispose();
                    mp3Stream = null;

                    // Check if we actually captured any audio
                    if (mp3Bytes.Length == 0)
                    {
                        MessageBox.Show("No audio was captured. Please check your microphone and try again.", 
                                      "No Audio Captured", MessageBoxButton.OK, MessageBoxImage.Warning);
                        recordingStatusText.Text = "No audio captured";
                        startRecordingButton.IsEnabled = true;
                        return;
                    }

                    // Upload to Supabase
                    var timestamp = DateTime.Now.ToString("yyyyMMddHHmmss");
                    var fileName = $"{username}_Q{currentQuestionIndex + 1}_{timestamp}.mp3";
                    
                    var recordingUrl = await _supabaseService.UploadAudioAsync(mp3Bytes, fileName);

                    // Save metadata to MongoDB
                    await _mongoDBService.SaveRecordingMetadataAsync(username, currentQuestionIndex + 1, recordingUrl);

                    // Update UI
                    statusText.Text = "Recording saved successfully!";
                    recordingStatusText.Text = "Ready to record";
                    startRecordingButton.IsEnabled = true;
                }

                if (isAdminExiting)
                {
                    // Remove keyboard hook
                    if (_hookID != IntPtr.Zero)
                    {
                        UnhookWindowsHookEx(_hookID);
                        _hookID = IntPtr.Zero;
                    }
                    this.Close();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error saving recording: {ex.Message}", "Save Error", MessageBoxButton.OK, MessageBoxImage.Error);
                recordingStatusText.Text = "Error occurred";
                startRecordingButton.IsEnabled = true;
            }

            if (waveIn != null)
            {
                waveIn.Dispose();
                waveIn = null;
            }
        }

        private void InterviewPage_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                InitializeCamera();
                
                // Set up keyboard hook for Alt+Tab blocking
                HookKeyboard();
                
                // Start the focus timer to ensure window stays on top
                focusTimer.Start();
                
                // Start the main timer after camera is initialized
                timer.Start();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error initializing camera: {ex.Message}\nPlease restart the application.", 
                              "Camera Error", MessageBoxButton.OK, MessageBoxImage.Error);
                this.Close();
            }
        }

        private void InitializeCamera()
        {
            try
            {
                // Clean up any existing video source
                if (videoSource != null)
                {
                    if (videoSource.IsRunning)
                    {
                        videoSource.SignalToStop();
                        videoSource.WaitForStop();
                    }
                    videoSource = null;
                }

                // Initialize new video source
                videoDevices = new FilterInfoCollection(FilterCategory.VideoInputDevice);
                if (videoDevices.Count > 0)
                {
                    videoSource = new VideoCaptureDevice(videoDevices[0].MonikerString);
                    videoSource.NewFrame += VideoSource_NewFrame;
                    videoSource.Start();
                }
                else
                {
                    throw new Exception("No camera devices found.");
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"Error initializing camera: {ex.Message}");
            }
        }

        private void VideoSource_NewFrame(object sender, NewFrameEventArgs eventArgs)
        {
            try
            {
                using (var bitmap = (Bitmap)eventArgs.Frame.Clone())
                {
                    var hBitmap = bitmap.GetHbitmap();
                    try
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            try
                            {
                                var bitmapSource = Imaging.CreateBitmapSourceFromHBitmap(
                                    hBitmap,
                                    IntPtr.Zero,
                                    Int32Rect.Empty,
                                    BitmapSizeOptions.FromEmptyOptions());

                                cameraFeed.Source = bitmapSource;
                            }
                            finally
                            {
                                DeleteObject(hBitmap);
                            }
                        }));
                    }
                    catch
                    {
                        DeleteObject(hBitmap);
                        throw;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error in NewFrame event: {ex}", "Frame Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        private void Timer_Tick(object sender, EventArgs e)
        {
            remainingTime = remainingTime.Subtract(TimeSpan.FromSeconds(1));
            timerText.Text = $"Time Remaining: {remainingTime:mm\\:ss}";

            if (remainingTime <= TimeSpan.Zero)
            {
                timer.Stop();
                EndInterview();
            }
        }

        private void EndInterview()
        {
            try
            {
                // Stop all timers
                timer.Stop();
                recordingTimer.Stop();
                focusTimer.Stop();

                // Stop any ongoing recording
                StopRecording();

                // Clean up camera resources
                if (videoSource != null)
                {
                    if (videoSource.IsRunning)
                    {
                        videoSource.SignalToStop();
                        videoSource.WaitForStop();
                    }
                    videoSource = null;
                }

                // Small delay to ensure all timers are stopped before showing message
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    // Show completion message
                    MessageBox.Show("Interview completed! All recordings have been saved.",
                                  "Interview Complete",
                                  MessageBoxButton.OK,
                                  MessageBoxImage.Information);

                    // Show final process completion popup
                    MessageBox.Show("The interview process is completed, application will get closed now.",
                                  "Process Complete",
                                  MessageBoxButton.OK,
                                  MessageBoxImage.Information);

                    // Close the application
                    Application.Current.Shutdown();
                }), DispatcherPriority.ApplicationIdle);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error ending interview: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void InterviewPage_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            try
            {
                // Clean up resources
                timer.Stop();
                recordingTimer.Stop();
                focusTimer.Stop();
                
                // Remove keyboard hook
                if (_hookID != IntPtr.Zero)
                {
                    UnhookWindowsHookEx(_hookID);
                    _hookID = IntPtr.Zero;
                }
                
                if (videoSource != null)
                {
                    if (videoSource.IsRunning)
                    {
                        videoSource.SignalToStop();
                        videoSource.WaitForStop();
                    }
                    videoSource = null;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error during cleanup: {ex}", "Cleanup Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void InterviewPage_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            // Prevent Alt+F4 and other system key combinations
            if (e.Key == System.Windows.Input.Key.System)
            {
                e.Handled = true;
            }

            // Prevent Alt+Tab
            if (e.Key == System.Windows.Input.Key.Tab && e.KeyboardDevice.Modifiers == System.Windows.Input.ModifierKeys.Alt)
            {
                e.Handled = true;
            }
        }

        private void EndInterview_Click(object sender, RoutedEventArgs e)
        {
            // Temporarily stop the focus timer to prevent interference with MessageBox
            focusTimer.Stop();
            
            MessageBox.Show(
                "You cannot end the interview now. Please complete all questions or wait for the interview to finish automatically after 45 minutes.",
                "Interview in Progress",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            
            // Restart the focus timer after MessageBox closes
                focusTimer.Start();
        }

        private void HelpButton_Click(object sender, RoutedEventArgs e)
        {
            // Temporarily stop the focus timer to prevent interference with MessageBox
            focusTimer.Stop();
            
            MessageBox.Show(
                "For technical support, please contact:\n\n" +
                "📞 Phone: +1-555-0123\n" +
                "📧 Email: support@company.com\n\n" +
                "Available Monday-Friday, 9 AM - 6 PM EST",
                "Help & Support",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            
            // Restart the focus timer after MessageBox closes
            focusTimer.Start();
        }

        private void InfoButton_Click(object sender, RoutedEventArgs e)
        {
            // Temporarily stop the focus timer to prevent interference with MessageBox
            focusTimer.Stop();
            
            var result = MessageBox.Show(
                "📋 How to Attend the Interview\n\n" +
                "🎥 1. Ensure your camera and microphone are working properly\n" +
                "💡 2. Find a quiet environment with good lighting\n" +
                "📖 3. Read each question carefully before recording\n" +
                "🎙️ 4. Click 'Start Recording' to begin your answer\n" +
                "⏱️ 5. You have 1 minute to answer each question\n" +
                "🎙️ 6. Speak clearly and confidently\n" +
                "⏰ 7. The interview will automatically end after 45 minutes\n\n" +
                "💡 Tip: Take a deep breath and stay calm throughout the interview!",
                "📚 Interview Instructions",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            
            // Restart the focus timer after MessageBox closes
            focusTimer.Start();
        }

        private void LiveRecordingInfo_Click(object sender, RoutedEventArgs e)
        {
            // Temporarily stop the focus timer to prevent interference with MessageBox
            focusTimer.Stop();
            
            var result = MessageBox.Show(
                "🎥 Live Recording Information\n\n" +
                "📹 Camera Recording:\n" +
                "   • Your camera is continuously recording during the interview\n" +
                "   • This helps verify your identity and monitor the interview process\n" +
                "   • Ensure good lighting and a clear background\n\n" +
                "🎤 Audio Recording:\n" +
                "   • Your microphone records your answers to each question\n" +
                "   • Each answer is limited to 1 minute\n" +
                "   • Speak clearly and at a normal volume\n\n" +
                "🔒 Privacy & Security:\n" +
                "   • All recordings are encrypted and securely stored\n" +
                "   • Recordings are only used for interview evaluation\n" +
                "   • Your privacy is protected throughout the process\n\n" +
                "✨ You're in safe hands!",
                "🎬 Live Recording Details",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            
            // Restart the focus timer after MessageBox closes
            focusTimer.Start();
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

                // Block Alt+Tab, Alt+Esc, Windows key, Ctrl+Tab, etc.
                if ((isAltDown && (vkCode == VK_TAB || vkCode == VK_ESCAPE)) || // Alt+Tab, Alt+Esc
                    vkCode == VK_LWIN || vkCode == VK_RWIN ||                    // Windows keys
                    (isCtrlDown && vkCode == VK_TAB) ||                         // Ctrl+Tab
                    (isAltDown && vkCode == 0x25) ||                            // Alt+Left Arrow
                    (isAltDown && vkCode == 0x27) ||                            // Alt+Right Arrow
                    (isAltDown && vkCode == 0x26) ||                            // Alt+Up Arrow
                    (isAltDown && vkCode == 0x28))                              // Alt+Down Arrow
                {
                    return (IntPtr)1; // Block the key
                }
            }
            return CallNextHookEx(_hookID, nCode, wParam, lParam);
        }

        private void FocusTimer_Tick(object sender, EventArgs e)
        {
            try
            {
                // Ensure window is always on top and focused
                if (!this.IsActive)
                {
                    this.Activate();
                }
                
                if (!this.Topmost)
                {
                    this.Topmost = true;
                }
                
                // Force window to front
                this.Focus();
            }
            catch (Exception ex)
            {
                // Silently handle any focus errors
                Console.WriteLine($"Focus error: {ex.Message}");
            }
        }

        private void AdminPasswordBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                AdminExit_Click(sender, e);
            }
        }

        private void AdminExit_Click(object sender, RoutedEventArgs e)
        {
            if (adminPasswordBox.Password == "admin123")
            {
                // Temporarily stop the focus timer to prevent interference with MessageBox
                focusTimer.Stop();
                
                var result = MessageBox.Show(
                    "Are you sure you want to exit the interview as admin?",
                    "Confirm Admin Exit",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.Yes)
                {
                    try
                    {
                        // Stop all timers
                        timer.Stop();
                        recordingTimer.Stop();
                        focusTimer.Stop();

                        if (isRecording)
                        {
                            isAdminExiting = true;
                            StopRecording();
                            // Do NOT close the window here; wait for WaveIn_RecordingStopped
                        }
                        else
                        {
                            // Clean up camera resources
                            if (videoSource != null)
                            {
                                if (videoSource.IsRunning)
                                {
                                    videoSource.SignalToStop();
                                    videoSource.WaitForStop();
                                }
                                videoSource = null;
                            }
                            // Remove keyboard hook
                            if (_hookID != IntPtr.Zero)
                            {
                                UnhookWindowsHookEx(_hookID);
                                _hookID = IntPtr.Zero;
                            }
                            this.Close();
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Error during admin exit: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
                else
                {
                    // Restart the focus timer if user cancels
                    focusTimer.Start();
                }
            }
            else
            {
                MessageBox.Show("Invalid admin password!", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                adminPasswordBox.Password = "";
            }
        }
    }
} 