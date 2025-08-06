using System;
using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AForge.Video;
using AForge.Video.DirectShow;
using System.IO;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using SafeExamBrowser.Services;
using Supabase;

namespace SafeExamBrowser
{
    [SupportedOSPlatform("windows")]
    public partial class CameraCaptureWindow : Window
    {
        private FilterInfoCollection videoDevices;
        private VideoCaptureDevice videoSource;
        private Bitmap latestFrame;
        private readonly MongoDBService _mongoDBService;
        private readonly SupabaseService _supabaseService;
        private string username;
        private AuthenticationService _authService;

        public CameraCaptureWindow(string username, AuthenticationService authService)
        {
            this.username = username;
            this._authService = authService;
            
            Console.WriteLine($"CameraCaptureWindow.Constructor: Called with authService: {(authService != null ? "NOT NULL" : "NULL")}");
            if (authService != null)
            {
                var userId = authService.GetCurrentUserId();
                var token = authService.GetCurrentToken();
                Console.WriteLine($"CameraCaptureWindow.Constructor: authService has UserId: {userId}, Token: {(token != null ? "Present" : "NULL")}");
            }
            
            InitializeComponent();
            
            // Initialize services
            _mongoDBService = new MongoDBService();
            _supabaseService = new SupabaseService(new Config.SupabaseSettings
            {
                Url = "https://hbouwugqybqjqedwrfkt.supabase.co",
                Key = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiJzdXBhYmFzZSIsInJlZiI6Imhib3V3dWdxeWJxanFlZHdyZmt0Iiwicm9sZSI6ImFub24iLCJpYXQiOjE3NDc4MDQzODMsImV4cCI6MjA2MzM4MDM4M30._Ea3JcWudg_x0H1CfcJeNNu6NnTpihoQJ5UefDZlbUI",
                BucketName = "login-photos"
            });
            
            // Set up event handlers
            this.Loaded += CameraCaptureWindow_Loaded;
            this.Closing += CameraCaptureWindow_Closing;
            
            // Set window properties
            this.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            this.ResizeMode = ResizeMode.NoResize;
            this.WindowStyle = WindowStyle.SingleBorderWindow;
            this.Topmost = true;
        }

        private void CameraCaptureWindow_Loaded(object sender, RoutedEventArgs e)
        {
            // Show immediate feedback to user
            cameraPreview.Source = null;
            
            // Initialize camera in background to avoid blocking UI
            _ = Task.Run(() =>
            {
                Dispatcher.Invoke(() => InitializeCamera());
            });
        }

        private void InitializeCamera()
        {
            try
            {
                videoDevices = new FilterInfoCollection(FilterCategory.VideoInputDevice);
                if (videoDevices.Count > 0)
                {
                    videoSource = new VideoCaptureDevice(videoDevices[0].MonikerString);
                    videoSource.NewFrame += VideoSource_NewFrame;
                    videoSource.Start();
                }
                else
                {
                    MessageBox.Show("No camera devices found.", "Camera Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error initializing camera: {ex.Message}", "Camera Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void VideoSource_NewFrame(object sender, NewFrameEventArgs eventArgs)
        {
            try
            {
                if (eventArgs.Frame == null) return;

                Bitmap newFrame = null;
                try
                {
                    newFrame = (Bitmap)eventArgs.Frame.Clone();
                    
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            if (latestFrame != null)
                            {
                                latestFrame.Dispose();
                            }
                            latestFrame = newFrame;

                            IntPtr hBitmap = latestFrame.GetHbitmap();
                            try
                            {
                                var bmpSource = Imaging.CreateBitmapSourceFromHBitmap(
                                    hBitmap,
                                    IntPtr.Zero,
                                    Int32Rect.Empty,
                                    BitmapSizeOptions.FromEmptyOptions());
                                cameraPreview.Source = bmpSource;
                            }
                            finally
                            {
                                DeleteObject(hBitmap);
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Error updating camera preview: {ex}");
                        }
                    }));
                }
                catch
                {
                    if (newFrame != null)
                    {
                        newFrame.Dispose();
                    }
                    throw;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in NewFrame event: {ex}");
            }
        }

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        private void CameraCaptureWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            StopCamera();
        }

        private void StopCamera()
        {
            try
            {
                if (videoSource != null)
                {
                    if (videoSource.IsRunning)
                    {
                        videoSource.SignalToStop();
                        videoSource.WaitForStop();
                    }
                    videoSource.NewFrame -= VideoSource_NewFrame;
                    videoSource = null;
                }
                if (latestFrame != null)
                {
                    latestFrame.Dispose();
                    latestFrame = null;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error stopping camera: {ex}");
            }
        }

        private void StartExam_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Console.WriteLine($"CameraCaptureWindow.StartExam_Click: Starting exam...");
                Console.WriteLine($"CameraCaptureWindow.StartExam_Click: _authService is: {(_authService != null ? "NOT NULL" : "NULL")}");
                
                // Stop camera first
                StopCamera();

                // Now show the instruction page
                Console.WriteLine($"CameraCaptureWindow.StartExam_Click: Creating InstructionPage...");
                var instructionPage = new InstructionPage(false, "user", _authService);
                instructionPage.Show();
                this.Close();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"CameraCaptureWindow.StartExam_Click: Error: {ex.Message}");
                MessageBox.Show($"Error transitioning to instruction page: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CaptureButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Capture the current frame
                if (latestFrame != null)
                {
                    // Add a visual feedback effect
                    captureButton.IsEnabled = false;
                    captureButton.Opacity = 0.5;

                    // Convert the captured frame to BitmapSource for preview
                    IntPtr hBitmap = latestFrame.GetHbitmap();
                    try
                    {
                        var bmpSource = Imaging.CreateBitmapSourceFromHBitmap(
                            hBitmap,
                            IntPtr.Zero,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions());
                        
                        // Show the captured image in preview
                        capturedImagePreview.Source = bmpSource;
                        
                        // Show the confirmation overlay with a fade-in effect
                        confirmOverlay.Opacity = 0;
                        confirmOverlay.Visibility = Visibility.Visible;
                        
                        // Animate the overlay fade-in
                        var fadeIn = new System.Windows.Media.Animation.DoubleAnimation
                        {
                            From = 0,
                            To = 1,
                            Duration = TimeSpan.FromMilliseconds(300)
                        };
                        confirmOverlay.BeginAnimation(UIElement.OpacityProperty, fadeIn);
                        
                        // Disable capture and stop buttons while showing preview
                        captureButton.IsEnabled = false;
                        stopButton.IsEnabled = false;
                    }
                    finally
                    {
                        DeleteObject(hBitmap);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error capturing image: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                captureButton.IsEnabled = true;
                captureButton.Opacity = 1;
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            // Animate the overlay fade-out
            var fadeOut = new System.Windows.Media.Animation.DoubleAnimation
            {
                From = 1,
                To = 0,
                Duration = TimeSpan.FromMilliseconds(300)
            };
            fadeOut.Completed += (s, args) =>
            {
                confirmOverlay.Visibility = Visibility.Collapsed;
                confirmOverlay.Opacity = 1;
            };
            confirmOverlay.BeginAnimation(UIElement.OpacityProperty, fadeOut);
            
            // Re-enable capture and stop buttons
            captureButton.IsEnabled = true;
            captureButton.Opacity = 1;
            stopButton.IsEnabled = true;
            
            // Clear the preview image
            capturedImagePreview.Source = null;

            // Reset cancel button style and content
            cancelButton.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(244, 67, 54)); // Material Design Red
            cancelButton.Foreground = System.Windows.Media.Brushes.White;
            var cancelText = new TextBlock
            {
                Text = "Cancel",
                FontSize = 14,
                Foreground = System.Windows.Media.Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            };
            cancelButton.Content = cancelText;
        }

        private async void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Disable UI elements while saving
                confirmButton.IsEnabled = false;
                cancelButton.IsEnabled = false;
                
                // Create a new StackPanel for the loading state
                var loadingPanel = new StackPanel
                {
                    Orientation = Orientation.Horizontal
                };
                
                var statusText = new TextBlock
                {
                    Text = "Saving...",
                    FontSize = 14,
                    Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(76, 175, 80)),
                    Foreground = System.Windows.Media.Brushes.White,
                    VerticalAlignment = VerticalAlignment.Center
                };
                
                loadingPanel.Children.Add(statusText);
                
                // Set the loading panel as button content and style
                confirmButton.Content = loadingPanel;
                confirmButton.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(76, 175, 80)); // Material Design Green
                confirmButton.Foreground = System.Windows.Media.Brushes.White;
                confirmButton.HorizontalContentAlignment = HorizontalAlignment.Center;
                confirmButton.VerticalContentAlignment = VerticalAlignment.Center;
                
                // Stop camera first to prevent resource conflicts
                await Task.Run(() =>
                {
                    if (videoSource != null && videoSource.IsRunning)
                    {
                        videoSource.SignalToStop();
                        videoSource.WaitForStop();
                    }
                });

                // Update status text
                await Dispatcher.InvokeAsync(() =>
                {
                    statusText.Text = "Saving image...";
                    statusText.HorizontalAlignment = HorizontalAlignment.Center;
                    statusText.VerticalAlignment = VerticalAlignment.Center;
                });

                // Use a MemoryStream to avoid temporary file I/O
                byte[] imageBytes;
                using (var ms = new MemoryStream())
                {
                    // Save the bitmap to the memory stream
                    latestFrame.Save(ms, System.Drawing.Imaging.ImageFormat.Jpeg);
                    imageBytes = ms.ToArray();
                }

                // Update status text
                await Dispatcher.InvokeAsync(() =>
                {
                    statusText.Text = "Uploading...";
                    statusText.HorizontalAlignment = HorizontalAlignment.Center;
                    statusText.VerticalAlignment = VerticalAlignment.Center;
                });

                try
                {
                    var fileName = $"Photo_{DateTime.Now:yyyyMMdd_HHmmss}.jpg";
                    var imageUrl = await _supabaseService.UploadImageAsync(imageBytes, fileName);

                    // Update status text
                    await Dispatcher.InvokeAsync(() =>
                    {
                        statusText.Text = "Saving...";
                        statusText.HorizontalAlignment = HorizontalAlignment.Center;
                        statusText.VerticalAlignment = VerticalAlignment.Center;
                    });

                    // Save to MongoDB with Supabase URL
                    await _mongoDBService.SaveUserDetailsAsync(username, imageUrl);

                    await Dispatcher.InvokeAsync(() =>
                    {
                        // Show success message with a more professional look
                        var result = MessageBox.Show(
                            "Photo has been successfully saved. Would you like to proceed to the exam?",
                            "Success",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Information);

                        if (result == MessageBoxResult.Yes)
                        {
                            StartExam_Click(sender, e);
                        }
                        else
                        {
                            // Reset the button state
                            var confirmPanel = new StackPanel
                            {
                                Orientation = Orientation.Horizontal
                            };
                            
                            var confirmText = new TextBlock
                            {
                                Text = "Confirm",
                                FontSize = 14,
                                Foreground = System.Windows.Media.Brushes.White,
                                VerticalAlignment = VerticalAlignment.Center
                            };
                            
                            confirmPanel.Children.Add(confirmText);
                            
                            confirmButton.Content = confirmPanel;
                            confirmButton.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(76, 175, 80)); // Material Design Green
                            confirmButton.Foreground = System.Windows.Media.Brushes.White;
                            confirmButton.IsEnabled = true;
                            cancelButton.IsEnabled = true;
                        }
                    });
                }
                catch (Exception ex)
                {
                    await Dispatcher.InvokeAsync(() =>
                    {
                        MessageBox.Show($"Error saving photo: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                        
                        // Reset the button state
                        var confirmPanel = new StackPanel
                        {
                            Orientation = Orientation.Horizontal
                        };
                        
                        var confirmText = new TextBlock
                        {
                            Text = "Confirm",
                            FontSize = 14,
                            Foreground = System.Windows.Media.Brushes.White,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        
                        confirmPanel.Children.Add(confirmText);
                        
                        confirmButton.Content = confirmPanel;
                        confirmButton.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(76, 175, 80)); // Material Design Green
                        confirmButton.Foreground = System.Windows.Media.Brushes.White;
                        confirmButton.IsEnabled = true;
                        cancelButton.IsEnabled = true;
                    });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error in photo capture process: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                
                // Reset the button state
                var confirmPanel = new StackPanel
                {
                    Orientation = Orientation.Horizontal
                };
                
                var confirmText = new TextBlock
                {
                    Text = "Confirm",
                    FontSize = 14,
                    Foreground = System.Windows.Media.Brushes.White,
                    VerticalAlignment = VerticalAlignment.Center
                };
                
                confirmPanel.Children.Add(confirmText);
                
                confirmButton.Content = confirmPanel;
                confirmButton.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(76, 175, 80)); // Material Design Green
                confirmButton.Foreground = System.Windows.Media.Brushes.White;
                confirmButton.IsEnabled = true;
                cancelButton.IsEnabled = true;
            }
        }

        private void StopCameraButton_Click(object sender, RoutedEventArgs e)
        {
            StopCamera();
            this.Close();
        }
    }
}