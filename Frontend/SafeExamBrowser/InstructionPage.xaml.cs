using System;
using System.Windows;
using System.Windows.Input;
using AForge.Video.DirectShow;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Drawing;
using System.Windows.Interop;
using Image = System.Windows.Controls.Image;
using MediaColor = System.Windows.Media.Color;
using System.Runtime.InteropServices;
using System.Linq;
using System.Windows.Threading;

namespace SafeExamBrowser
{
    public partial class InstructionPage : Window
    {
        private bool isAdmin = false;
        private string username;
        private VideoCaptureDevice videoSource;
        private const int VK_SNAPSHOT = 0x2C;
        private const int SC_PRINTSCREEN = 0x0001;
        private const int WM_SYSCOMMAND = 0x0112;

        public InstructionPage(bool isAdmin, string username)
        {
            InitializeComponent();
            this.isAdmin = isAdmin;
            this.username = username;
            this.PreviewKeyDown += InstructionPage_PreviewKeyDown;
            
            // Request permissions immediately after window creation
            Dispatcher.BeginInvoke(new Action(() =>
            {
                RequestPermissions();
            }), DispatcherPriority.Loaded);
        }

        private void InstructionPage_Loaded(object sender, RoutedEventArgs e)
        {
            // Remove direct device initialization from here
            // It will be called from RequestPermissions after permission is granted
        }

        private void RequestPermissions()
        {
            try
            {
                // Show permission popup first
                if (ShowPermissionPopup())
                {
                    // Only after user clicks OK, check for devices
                    var videoDevices = new FilterInfoCollection(FilterCategory.VideoInputDevice);
                    if (videoDevices.Count > 0)
                    {
                        // Initialize devices after permission is granted
                        InitializeDevices();
                    }
                    else
                    {
                        MessageBox.Show("No camera devices found.", "Camera Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
                else
                {
                    MessageBox.Show("Camera and microphone access is required to proceed. You must allow permissions to continue.",
                                    "Permission Required", MessageBoxButton.OK, MessageBoxImage.Warning);
                    // Keep showing the popup until user allows
                    RequestPermissions();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error requesting permissions: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                // Retry after a short delay
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    RequestPermissions();
                }), DispatcherPriority.Loaded);
            }
        }

        private bool ShowPermissionPopup()
        {
            var result = MessageBox.Show(
                "This application requires access to your camera and microphone. Please allow access to continue.",
                "Permission Required",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Information);
            return result == MessageBoxResult.OK;
        }

        private void InitializeDevices()
        {
            try
            {
                // Check camera
                var videoDevices = new FilterInfoCollection(FilterCategory.VideoInputDevice);
                if (videoDevices.Count > 0)
                {
                    videoSource = new VideoCaptureDevice(videoDevices[0].MonikerString);
                    videoSource.NewFrame += VideoSource_NewFrame;
                    try
                    {
                        videoSource.Start();
                        cameraAccessCheckbox.IsChecked = true;
                        cameraAccessCheckbox.Content = "Camera is working and accessible ✓";
                    }
                    catch (Exception)
                    {
                        // Permission denied or device error
                        cameraAccessCheckbox.IsChecked = false;
                        cameraAccessCheckbox.Content = "Camera access denied ❌";
                        MessageBox.Show("Camera access was denied. Please allow camera access to continue.",
                            "Camera Access Required", MessageBoxButton.OK, MessageBoxImage.Warning);
                        // Retry permission
                        if (ShowPermissionPopup())
                        {
                            var tempVideoSource = new VideoCaptureDevice(videoDevices[0].MonikerString);
                            tempVideoSource.Start(); // This triggers the Windows permission prompt
                            tempVideoSource.SignalToStop();
                            tempVideoSource.WaitForStop();
                            InitializeDevices();
                        }
                    }
                }
                else
                {
                    cameraAccessCheckbox.IsChecked = false;
                    cameraAccessCheckbox.Content = "Camera access denied ❌";
                    MessageBox.Show("No camera devices found.", "Camera Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                }

                // Check microphone
                var audioDevices = new FilterInfoCollection(FilterCategory.AudioInputDevice);
                if (audioDevices.Count > 0)
                {
                    microphoneAccessCheckbox.IsChecked = true;
                    microphoneAccessCheckbox.Content = "Microphone is working and accessible ✓";
                }
                else
                {
                    microphoneAccessCheckbox.IsChecked = false;
                    microphoneAccessCheckbox.Content = "Microphone access denied ❌";
                    MessageBox.Show("No microphone devices found.", "Microphone Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                cameraAccessCheckbox.IsChecked = false;
                microphoneAccessCheckbox.IsChecked = false;
                cameraAccessCheckbox.Content = "Camera access denied ❌";
                microphoneAccessCheckbox.Content = "Microphone access denied ❌";
                MessageBox.Show($"Error initializing devices: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void VideoSource_NewFrame(object sender, AForge.Video.NewFrameEventArgs eventArgs)
        {
            // We don't need to display the camera feed on the instruction page
            // Just keep the camera running for verification
        }

        private void StartExam_Click(object sender, RoutedEventArgs e)
        {
            // Check if all required devices are available
            if (!cameraAccessCheckbox.IsChecked ?? false)
            {
                MessageBox.Show("Camera is required but not available. Please connect a camera and restart the application.", 
                              "Camera Required", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!microphoneAccessCheckbox.IsChecked ?? false)
            {
                MessageBox.Show("Microphone is required but not available. Please connect a microphone and restart the application.", 
                              "Microphone Required", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Check if user has confirmed reading the instructions
            if (!confirmationCheckbox.IsChecked ?? false)
            {
                MessageBox.Show("Please confirm that you have read and understood all the instructions.", 
                              "Confirmation Required", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (videoSource != null && videoSource.IsRunning)
            {
                videoSource.SignalToStop();
                videoSource.WaitForStop();
            }

            var examPage = new ExamPage();
            examPage.Show();
            this.Close();
        }

        private void InstructionPage_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (isAdmin && e.Key == Key.Escape)
            {
                if (videoSource != null && videoSource.IsRunning)
                {
                    videoSource.SignalToStop();
                    videoSource.WaitForStop();
                }
                this.Close();
            }
        }

        private void ExitButton_Click(object sender, RoutedEventArgs e)
        {
            if (adminPasswordBox.Password == "admin123")
            {
                try
                {
                    // Stop camera if running
                if (videoSource != null && videoSource.IsRunning)
                {
                    videoSource.SignalToStop();
                    videoSource = null;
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
                    MessageBox.Show($"Error during admin exit: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            else
            {
                MessageBox.Show("Invalid admin password!", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                adminPasswordBox.Password = "";
            }
        }

        private void AdminPasswordBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                ExitButton_Click(sender, e);
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // Only allow closing through admin exit
            if (adminPasswordBox.Password != "admin123")
            {
                e.Cancel = true;
                MessageBox.Show("You cannot close the window during the exam. Please use the admin exit if you are an administrator.", 
                              "Warning", 
                              MessageBoxButton.OK, 
                              MessageBoxImage.Warning);
            }
            else
            {
                // Stop camera when closing
                if (videoSource != null && videoSource.IsRunning)
                {
                    videoSource.SignalToStop();
                    videoSource = null;
                }
            }
            base.OnClosing(e);
        }

        // Add this static method to stop any running camera
        public static void StopAnyCamera()
        {
            foreach (Window win in Application.Current.Windows)
            {
                if (win is InstructionPage ip && ip.videoSource != null && ip.videoSource.IsRunning)
                {
                    ip.videoSource.SignalToStop();
                    ip.videoSource.WaitForStop();
                    ip.videoSource = null;
                }
            }
        }
    }
} 