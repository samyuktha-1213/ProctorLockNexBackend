using System;
using System.Windows;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace TechnicalInterview
{
    public partial class VoiceCheckWindow : Window
    {
        private bool isRecording = false;
        private bool hasRecorded = false;
        private DispatcherTimer audioLevelTimer;

        public VoiceCheckWindow()
        {
            InitializeComponent();
            InitializeAudioLevelTimer();
        }

        private void InitializeAudioLevelTimer()
        {
            audioLevelTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(100)
            };
            audioLevelTimer.Tick += AudioLevelTimer_Tick;
        }

        private void AudioLevelTimer_Tick(object sender, EventArgs e)
        {
            if (isRecording)
            {
                // Simulate audio level changes
                Random random = new Random();
                double audioLevel = random.Next(20, 80);
                audioLevelBar.Value = audioLevel;
                
                if (audioLevel > 50)
                {
                    audioLevelText.Text = "Good audio level detected";
                    audioLevelText.Foreground = System.Windows.Media.Brushes.Green;
                }
                else if (audioLevel > 20)
                {
                    audioLevelText.Text = "Low audio level detected";
                    audioLevelText.Foreground = System.Windows.Media.Brushes.Orange;
                }
                else
                {
                    audioLevelText.Text = "No audio detected";
                    audioLevelText.Foreground = System.Windows.Media.Brushes.Red;
                }
            }
        }

        private void StartRecordingButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                isRecording = true;
                startRecordingButton.IsEnabled = false;
                stopRecordingButton.IsEnabled = true;
                playRecordingButton.IsEnabled = false;
                
                recordingStatusBorder.Visibility = Visibility.Visible;
                recordingStatusText.Text = "Recording in progress...";
                
                // Start audio level simulation
                audioLevelTimer.Start();
                
                // In a real implementation, you would start actual audio recording here
                Console.WriteLine("Started voice recording simulation");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error starting recording: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void StopRecordingButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                isRecording = false;
                startRecordingButton.IsEnabled = true;
                stopRecordingButton.IsEnabled = false;
                playRecordingButton.IsEnabled = true;
                
                recordingStatusBorder.Visibility = Visibility.Collapsed;
                hasRecorded = true;
                
                // Stop audio level simulation
                audioLevelTimer.Stop();
                
                // Reset audio level
                audioLevelBar.Value = 0;
                audioLevelText.Text = "Recording completed";
                audioLevelText.Foreground = System.Windows.Media.Brushes.Green;
                
                // In a real implementation, you would stop actual audio recording here
                Console.WriteLine("Stopped voice recording simulation");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error stopping recording: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void PlayRecordingButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (hasRecorded)
                {
                    // In a real implementation, you would play back the recorded audio here
                    MessageBox.Show("Playing back recorded audio...\n\n(In a real implementation, this would play the actual recorded audio)", 
                                  "Audio Playback", MessageBoxButton.OK, MessageBoxImage.Information);
                    
                    // Enable proceed button after successful playback
                    proceedButton.IsEnabled = true;
                }
                else
                {
                    MessageBox.Show("Please record something first before playing back.", 
                                  "No Recording", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error playing recording: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ProceedButton_Click(object sender, RoutedEventArgs e)
        {
            // Close this window and proceed to the actual interview
            this.DialogResult = true;
            this.Close();
        }
    }
}
