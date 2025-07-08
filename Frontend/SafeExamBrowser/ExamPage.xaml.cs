using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using AForge.Video.DirectShow;
using System.Windows.Media.Imaging;
using System.Drawing;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Media;
using System.Globalization;
using System.Windows.Data;
using System.Linq;
using System.Threading.Tasks;

namespace SafeExamBrowser
{
    public partial class ExamPage : Window, INotifyPropertyChanged
    {
        private DispatcherTimer examTimer;
        private TimeSpan remainingTime;
        private int currentQuestionIndex = 0;
        private List<QuestionBase> questions;
        private List<int> userAnswers;
        private VideoCaptureDevice videoSource;
        private FilterInfoCollection videoDevices;
        private Bitmap latestFrame;
        private bool isCameraInitialized = false;
        public ObservableCollection<SectionSummary> Sections { get; set; }
        private int currentSection = 1; // Track current section (1: Aptitude, 2: Technical, 3: Coding)
        private bool _isSubmitting = false;
        private object _submitLock = new object(); // Lock object for thread safety
        private bool _isBreakTransition = false; // Flag to prevent closing during break transitions

        // Add a property for the sidebar header
        public string SidebarHeader { get; set; }

        public ExamPage()
        {
            InitializeComponent();
            DataContext = this;
            InitializeExam();
            this.Loaded += ExamPage_Loaded;
            this.PreviewKeyDown += ExamPage_PreviewKeyDown;
            
            // Ensure the window starts with full opacity
            this.Opacity = 1.0;
        }

        private void ExamPage_Loaded(object sender, RoutedEventArgs e)
        {
            InitializeCamera();
            InitializeExam();
            ForceRefreshSubmitButton(); // Ensure submit button is in correct state
        }

        private void InitializeCamera()
        {
            try
            {
                if (isCameraInitialized) return;

                videoDevices = new FilterInfoCollection(FilterCategory.VideoInputDevice);
                if (videoDevices.Count > 0)
                {
                    videoSource = new VideoCaptureDevice(videoDevices[0].MonikerString);
                    videoSource.NewFrame += VideoSource_NewFrame;
                    videoSource.Start();
                    isCameraInitialized = true;
                    Console.WriteLine("Camera started successfully");
                }
                else
                {
                    MessageBox.Show("No camera devices found.", "Camera Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error initializing camera: {ex.Message}", "Camera Error", MessageBoxButton.OK, MessageBoxImage.Error);
                Console.WriteLine($"Camera initialization error: {ex}");
            }
        }

        private void VideoSource_NewFrame(object sender, AForge.Video.NewFrameEventArgs eventArgs)
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
            {
                return; // Skip camera processing on unsupported platforms
            }

            try
            {
                if (latestFrame != null)
                {
                    latestFrame.Dispose();
                }

                latestFrame = (Bitmap)eventArgs.Frame.Clone();
                Dispatcher.Invoke(() =>
                {
                    try
                    {
#if NET6_0_OR_GREATER
                        if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
                        {
                            Console.WriteLine("Camera preview is only supported on Windows 6.1 and later.");
                            return;
                        }
#endif
                        IntPtr hBitmap = latestFrame.GetHbitmap();
                        var bmpSource = Imaging.CreateBitmapSourceFromHBitmap(
                            hBitmap,
                            IntPtr.Zero,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions());
                        cameraPreview.Source = bmpSource;
                        DeleteObject(hBitmap);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error updating camera preview: {ex}");
                    }
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in NewFrame event: {ex}");
            }
        }

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        // Public method to signal readiness for application shutdown without showing closing popup
        public void PrepareForApplicationShutdown()
        {
            lock (_submitLock)
            {
                _isSubmitting = true;
                Console.WriteLine("PrepareForApplicationShutdown: _isSubmitting set to true");
            }
        }

        // Centralized method to handle application shutdown
        private void ShutdownApplication()
        {
            try
            {
                Console.WriteLine("DEBUG: ShutdownApplication - START");
                
                // Stop the exam timer
                if (examTimer != null && examTimer.IsEnabled)
                {
                    examTimer.Stop();
                }

                // Stop the camera
                StopCamera();

                // Set submitting flag to prevent any interference
                lock (_submitLock)
                {
                    _isSubmitting = true;
                }

                // Force immediate shutdown without any delays
                Console.WriteLine("DEBUG: ShutdownApplication - Immediate shutdown");
                        
                // Set shutdown mode to prevent window closing events from blocking
                Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                        
                // Set MainWindow to null to prevent it from showing
                Application.Current.MainWindow = null;
                
                // Close all existing windows first
                foreach (Window window in Application.Current.Windows)
                        {
                            try
                            {
                        window.Close();
                            }
                            catch (Exception ex)
                            {
                        Console.WriteLine($"DEBUG: Error closing window {window.GetType().Name}: {ex.Message}");
                    }
                }
                
                // Force application shutdown immediately
                Application.Current.Shutdown();
                
                // If Application.Current.Shutdown() doesn't work, force exit
                        Environment.Exit(0);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"DEBUG: ShutdownApplication - Error: {ex.Message}");
                // Final fallback - force exit
                Environment.Exit(0);
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            Console.WriteLine($"OnClosing: _isSubmitting = {_isSubmitting}, _isBreakTransition = {_isBreakTransition}, adminPassword = '{adminPasswordBox.Password}'");
            
            // Allow closing during break transitions or submission
            if (_isBreakTransition || _isSubmitting)
            {
                Console.WriteLine("OnClosing: Allowing close - break transition or submitting");
                try
                {
                    StopCamera();
                    if (examTimer != null && examTimer.IsEnabled)
                    {
                        examTimer.Stop();
                    }
                    Console.WriteLine("OnClosing: Cleanup completed successfully");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error during cleanup: {ex}");
                }
                return;
            }
            
            // Only show popup and cancel close if not submitting AND admin password is not correct.
            // During submission (_isSubmitting is true), this check is skipped.
            // This also prevents the popup during application shutdown initiated by submit button,
            // because submit button sets _isSubmitting to true before Application.Current.Shutdown().
            if (!_isSubmitting && adminPasswordBox.Password != "admin123")
            {
                Console.WriteLine("OnClosing: Cancelling close - not submitting and not admin");
                e.Cancel = true;
                MessageBox.Show("You cannot close the window during the exam. Please use the admin exit if you are an administrator.", 
                              "Warning", 
                              MessageBoxButton.OK, 
                              MessageBoxImage.Warning);
                return;
            }

            Console.WriteLine("OnClosing: Allowing close - either submitting or admin");

            // If we reach here, either submitting, admin, or application is shutting down, so allow close and perform cleanup.
            try
            {
                StopCamera();
                if (examTimer != null && examTimer.IsEnabled)
                {
                    examTimer.Stop();
                }
                Console.WriteLine("OnClosing: Cleanup completed successfully");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error during cleanup: {ex}");
            }
        }

        private void StopCamera()
        {
            try
            {
                if (videoSource != null && videoSource.IsRunning)
                {
                    videoSource.SignalToStop();
                    videoSource.WaitForStop();
                    videoSource = null;
                }
                if (latestFrame != null && OperatingSystem.IsWindowsVersionAtLeast(6, 1))
                {
                    latestFrame.Dispose();
                    latestFrame = null;
                }
                isCameraInitialized = false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error stopping camera: {ex}");
            }
        }

        private void InitializeExam()
        {
            // Initialize timer for first section (Aptitude)
            remainingTime = TimeSpan.FromMinutes(30);
            examTimer = new DispatcherTimer();
            examTimer.Interval = TimeSpan.FromSeconds(1);
            examTimer.Tick += ExamTimer_Tick;
            examTimer.Start();

            // Initialize questions
            LoadQuestions();

            // Show first question
            DisplayCurrentQuestion();
            
            // Initialize sidebar to show only current section - use Dispatcher to ensure it happens after UI is ready
            Dispatcher.BeginInvoke(new Action(() =>
            {
                Console.WriteLine("DEBUG: InitializeExam - Calling UpdateSidebarVisibility after UI is ready");
                UpdateSidebarVisibility();
            }), DispatcherPriority.Loaded);
        }

        private void LoadQuestions()
        {
            // Create sections
            var sections = new List<SectionViewModel>
            {
                new SectionViewModel 
                { 
                    SectionName = "Aptitude Questions",
                    SectionIndex = 1,
                    Questions = Enumerable.Range(1, 25).Select(i => new QuestionViewModel 
                    { 
                        Number = i,
                        Status = QuestionStatus.NotVisited,
                        SectionIndex = 1
                    }).ToList()
                },
                new SectionViewModel 
                { 
                    SectionName = "Technical Questions",
                    SectionIndex = 2,
                    Questions = Enumerable.Range(1, 25).Select(i => new QuestionViewModel 
                    { 
                        Number = i,
                        Status = QuestionStatus.NotVisited,
                        SectionIndex = 2
                    }).ToList()
                },
                new SectionViewModel 
                { 
                    SectionName = "Coding Questions",
                    SectionIndex = 3,
                    Questions = Enumerable.Range(1, 2).Select(i => new QuestionViewModel 
                    { 
                        Number = i,
                        Status = QuestionStatus.NotVisited,
                        SectionIndex = 3
                    }).ToList()
                }
            };

            // Don't set ItemsSource here - let UpdateSidebarVisibility handle it
            // This prevents the initial data binding from overriding our section-specific visibility
            Console.WriteLine("DEBUG: LoadQuestions - Skipping initial ItemsSource binding");

            // Initialize questions list with actual questions
            questions = new List<QuestionBase>();
            
            // Add 25 Aptitude Questions
            questions.Add(new McqQuestion
            {
                Text = "If 8 workers can complete a project in 12 days working 6 hours per day, how many days will it take 6 workers to complete the same project working 8 hours per day?",
                Options = new List<string> { "10 days", "12 days", "14 days", "16 days" },
                CorrectAnswer = 1 // B) 12 days
            });
            questions.Add(new McqQuestion
            {
                Text = "A train 150 meters long is running at 68 km/hr. How long will it take to cross a platform 250 meters long?",
                Options = new List<string> { "20 seconds", "21.5 seconds", "22.5 seconds", "24 seconds" },
                CorrectAnswer = 2 // C) 22.5 seconds
            });
            questions.Add(new McqQuestion
            {
                Text = "In a class of 50 students, 40% are girls. If 5 more girls join the class, what will be the new percentage of girls?",
                Options = new List<string> { "44%", "45%", "46%", "48%" },
                CorrectAnswer = 2 // C) 46%
            });
            questions.Add(new McqQuestion
            {
                Text = "A shopkeeper bought 100 pens at ₹12 each. He sold 80% of them at ₹15 each and the rest at a discount of 25% on the selling price. What is his overall profit percentage?",
                Options = new List<string> { "15%", "18%", "20%", "22%" },
                CorrectAnswer = 2 // C) 20%
            });
            questions.Add(new McqQuestion
            {
                Text = "What principal amount will earn ₹3600 as interest in 2 years at 6% per annum simple interest?",
                Options = new List<string> { "₹30,000", "₹32,000", "₹36,000", "₹40,000" },
                CorrectAnswer = 0 // A) ₹30,000
            });
            questions.Add(new McqQuestion
            {
                Text = "If 3:5 = x:40, what is the value of x?",
                Options = new List<string> { "24", "25", "27", "28" },
                CorrectAnswer = 0 // A) 24
            });
            questions.Add(new McqQuestion
            {
                Text = "The average age of a team of 11 players is 24 years. If the coach aged 38 years joins the team, what will be the new average age?",
                Options = new List<string> { "25 years", "25.5 years", "26 years", "26.5 years" },
                CorrectAnswer = 1 // B) 25.5 years
            });
            questions.Add(new McqQuestion
            {
                Text = "Find the next number in the series: 3, 8, 15, 24, 35, ?",
                Options = new List<string> { "45", "48", "50", "52" },
                CorrectAnswer = 1 // B) 48
            });
            questions.Add(new McqQuestion
            {
                Text = "If COMPUTER is coded as RFUVQNPC, how will PRINTER be coded?",
                Options = new List<string> { "QSJOUFQ", "SFUOJSQ", "QSJOUFS", "SFUOJSP" },
                CorrectAnswer = 2 // C) QSJOUFS
            });
            questions.Add(new McqQuestion
            {
                Text = "A man said to a lady, \"Your mother's husband's sister is my aunt.\" How is the lady related to the man?",
                Options = new List<string> { "Cousin", "Sister", "Niece", "Aunt" },
                CorrectAnswer = 0 // A) Cousin
            });
            questions.Add(new McqQuestion
            {
                Text = "Walking 50m towards South from my home, I turned right and walked 30m. Then I turned right again and walked 50m. How far am I from my home?",
                Options = new List<string> { "30m", "50m", "80m", "130m" },
                CorrectAnswer = 0 // A) 30m
            });
            questions.Add(new McqQuestion
            {
                Text = "Book : Pages :: Tree : ?",
                Options = new List<string> { "Branches", "Leaves", "Fruits", "Roots" },
                CorrectAnswer = 1 // B) Leaves
            });
            questions.Add(new McqQuestion
            {
                Text = "Arrange in logical sequence: 1. Graduation 2. Job 3. School 4. Birth 5. College",
                Options = new List<string> { "4,3,1,5,2", "4,3,5,1,2", "4,1,3,5,2", "4,2,3,5,1" },
                CorrectAnswer = 1 // B) 4,3,5,1,2
            });
            questions.Add(new McqQuestion
            {
                Text = "Statement:\nAll cats are animals. Some animals are wild.\n\n" +
                      "Conclusions:\nI. Some cats are wild.\nII. All wild beings are cats.",
                Options = new List<string> { "Only I follows", "Only II follows", "Both I and II follow", "Neither I nor II follows" },
                CorrectAnswer = 3 // D) Neither follows
            });
            questions.Add(new McqQuestion
            {
                Text = "What comes next in the pattern? AZ, BY, CX, DW, ?",
                Options = new List<string> { "EV", "VE", "FU", "UF" },
                CorrectAnswer = 0 // A) EV
            });
            questions.Add(new McqQuestion
            {
                Text = "BENEVOLENT is most similar to:",
                Options = new List<string> { "Beneficial", "Kindly", "Generous", "Hostile" },
                CorrectAnswer = 1 // B) Kindly
            });
            questions.Add(new McqQuestion
            {
                Text = "ACQUIESCE is opposite to:",
                Options = new List<string> { "Resist", "Accept", "Agree", "Consent" },
                CorrectAnswer = 0 // A) Resist
            });
            questions.Add(new McqQuestion
            {
                Text = "The company announced (A)/ that they were going (B)/ to launch a new product (C)/ in the next weeks (D)",
                Options = new List<string> { "A", "B", "C", "D" },
                CorrectAnswer = 3 // D) Error in "in the next weeks"
            });
            questions.Add(new McqQuestion
            {
                Text = "The project was completed _______ schedule, but _______ budget.",
                Options = new List<string> { "on, above", "before, within", "on, within", "before, above" },
                CorrectAnswer = 0 // A) on, above
            });
            questions.Add(new McqQuestion
            {
                Text = "Passage: The advent of artificial intelligence has transformed various industries, from healthcare to transportation. While AI offers numerous benefits, it also raises ethical concerns about privacy and job displacement.\n\nWhat is the main theme of the passage?",
                Options = new List<string> { "Benefits of AI in healthcare", "Impact of AI on transportation", "Dual nature of AI's impact", "Ethical concerns about AI" },
                CorrectAnswer = 2 // C) Dual nature of AI's impact
            });
            questions.Add(new McqQuestion
            {
                Text = "Monthly Sales Data (in units):\n\n" +
                      "     Jan: 120     |     Feb: 150     |     Mar: 180\n" +
                      "     Apr: 140     |     May: 200     |     Jun: 160\n\n" +
                      "Question: What was the average monthly sale for the first quarter (Jan-Mar)?",
                Options = new List<string> { "140", "150", "160", "170" },
                CorrectAnswer = 1 // B) 150
            });
            questions.Add(new McqQuestion
            {
                Text = "Monthly Sales Data (in units):\n\n" +
                      "     Jan: 120     |     Feb: 150     |     Mar: 180\n" +
                      "     Apr: 140     |     May: 200     |     Jun: 160\n\n" +
                      "Question: What was the percentage increase in sales from January to May?",
                Options = new List<string> { "60%", "66.67%", "70%", "75%" },
                CorrectAnswer = 1 // B) 66.67%
            });
            questions.Add(new McqQuestion
            {
                Text = "Monthly Sales Data (in units):\n\n" +
                      "     Jan: 120     |     Feb: 150     |     Mar: 180\n" +
                      "     Apr: 140     |     May: 200     |     Jun: 160\n\n" +
                      "Question: In which month was the highest month-to-month percentage increase recorded?",
                Options = new List<string> { "February", "March", "May", "June" },
                CorrectAnswer = 0 // A) February - 25% increase
            });
            questions.Add(new McqQuestion
            {
                Text = "Monthly Sales Data (in units):\n\n" +
                      "     Jan: 120     |     Feb: 150     |     Mar: 180\n" +
                      "     Apr: 140     |     May: 200     |     Jun: 160\n\n" +
                      "Question: How many months showed sales above the 6-month average?",
                Options = new List<string> { "2", "3", "4", "5" },
                CorrectAnswer = 1 // B) 3 months
            });
            questions.Add(new McqQuestion
            {
                Text = "Monthly Sales Data (in units):\n\n" +
                      "     Jan: 120     |     Feb: 150     |     Mar: 180\n" +
                      "     Apr: 140     |     May: 200     |     Jun: 160\n\n" +
                      "Question: If the trend continues, what would be the expected sales for July?",
                Options = new List<string> { "170", "180", "190", "200" },
                CorrectAnswer = 1 // B) 180
            });

            // Add 25 Technical Questions
            questions.Add(new McqQuestion
            {
                Text = "Which of the following is NOT a valid data type in Python?",
                Options = new List<string> { "list", "tuple", "array", "dictionary" },
                CorrectAnswer = 2 // array
            });
            questions.Add(new McqQuestion
            {
                Text = "What is the time complexity of binary search?",
                Options = new List<string> { "O(1)", "O(log n)", "O(n)", "O(n log n)" },
                CorrectAnswer = 1 // O(log n)
            });
            questions.Add(new McqQuestion
            {
                Text = "Which HTTP method is used to create a new resource?",
                Options = new List<string> { "GET", "POST", "PUT", "DELETE" },
                CorrectAnswer = 1 // POST
            });
            questions.Add(new McqQuestion
            {
                Text = "What is the primary purpose of a foreign key in a database?",
                Options = new List<string> { 
                    "To ensure data uniqueness",
                    "To establish relationships between tables",
                    "To improve query performance",
                    "To encrypt sensitive data"
                },
                CorrectAnswer = 1 // To establish relationships between tables
            });
            questions.Add(new McqQuestion
            {
                Text = "Which of the following is NOT a valid JavaScript variable declaration?",
                Options = new List<string> { "let x = 5;", "const x = 5;", "var x = 5;", "variable x = 5;" },
                CorrectAnswer = 3 // variable x = 5;
            });
            questions.Add(new McqQuestion
            {
                Text = "What is the output of 'print(type([]))' in Python?",
                Options = new List<string> { "<class 'array'>", "<class 'list'>", "<class 'tuple'>", "<class 'set'>" },
                CorrectAnswer = 1 // <class 'list'>
            });
            questions.Add(new McqQuestion
            {
                Text = "Which of the following is NOT a valid CSS selector?",
                Options = new List<string> { "#id", ".class", "@element", "element" },
                CorrectAnswer = 2 // @element
            });
            questions.Add(new McqQuestion
            {
                Text = "What is the purpose of the 'git merge' command?",
                Options = new List<string> { 
                    "To create a new branch",
                    "To combine changes from different branches",
                    "To delete a branch",
                    "To push changes to remote repository"
                },
                CorrectAnswer = 1 // To combine changes from different branches
            });
            questions.Add(new McqQuestion
            {
                Text = "Which of the following is NOT a valid SQL aggregate function?",
                Options = new List<string> { "COUNT", "SUM", "AVERAGE", "MAX" },
                CorrectAnswer = 2 // AVERAGE
            });
            questions.Add(new McqQuestion
            {
                Text = "What is the purpose of the 'finally' block in a try-catch statement?",
                Options = new List<string> { 
                    "To handle exceptions",
                    "To execute code regardless of whether an exception occurs",
                    "To define custom exceptions",
                    "To skip exception handling"
                },
                CorrectAnswer = 1 // To execute code regardless of whether an exception occurs
            });
            questions.Add(new McqQuestion
            {
                Text = "Which of the following is NOT a valid HTTP status code?",
                Options = new List<string> { "200", "404", "500", "999" },
                CorrectAnswer = 3 // 999
            });
            questions.Add(new McqQuestion
            {
                Text = "What is the purpose of the 'this' keyword in JavaScript?",
                Options = new List<string> { 
                    "To create a new object",
                    "To refer to the current object",
                    "To declare a variable",
                    "To define a function"
                },
                CorrectAnswer = 1 // To refer to the current object
            });
            questions.Add(new McqQuestion
            {
                Text = "Which of the following is NOT a valid Python list method?",
                Options = new List<string> { "append()", "insert()", "add()", "remove()" },
                CorrectAnswer = 2 // add()
            });
            questions.Add(new McqQuestion
            {
                Text = "What is the purpose of the 'async' keyword in JavaScript?",
                Options = new List<string> { 
                    "To create a synchronous function",
                    "To create an asynchronous function",
                    "To pause execution",
                    "To terminate execution"
                },
                CorrectAnswer = 1 // To create an asynchronous function
            });
            questions.Add(new McqQuestion
            {
                Text = "Which of the following is NOT a valid database normalization form?",
                Options = new List<string> { "1NF", "2NF", "3NF", "4NF" },
                CorrectAnswer = 3 // 4NF
            });
            questions.Add(new McqQuestion
            {
                Text = "What is the purpose of the 'virtual' keyword in C++?",
                Options = new List<string> { 
                    "To create a virtual machine",
                    "To enable polymorphism",
                    "To allocate memory",
                    "To declare a constant"
                },
                CorrectAnswer = 1 // To enable polymorphism
            });
            questions.Add(new McqQuestion
            {
                Text = "Which of the following is NOT a valid HTML5 semantic element?",
                Options = new List<string> { "<header>", "<footer>", "<content>", "<nav>" },
                CorrectAnswer = 2 // <content>
            });
            questions.Add(new McqQuestion
            {
                Text = "What is the purpose of the 'volatile' keyword in Java?",
                Options = new List<string> { 
                    "To make a variable constant",
                    "To ensure thread safety",
                    "To improve performance",
                    "To enable garbage collection"
                },
                CorrectAnswer = 1 // To ensure thread safety
            });
            questions.Add(new McqQuestion
            {
                Text = "Which of the following is NOT a valid design pattern?",
                Options = new List<string> { "Singleton", "Factory", "Builder", "Compiler" },
                CorrectAnswer = 3 // Compiler
            });
            questions.Add(new McqQuestion
            {
                Text = "What is the purpose of the 'yield' keyword in Python?",
                Options = new List<string> { 
                    "To stop execution",
                    "To create a generator function",
                    "To handle exceptions",
                    "To define a class"
                },
                CorrectAnswer = 1 // To create a generator function
            });
            questions.Add(new McqQuestion
            {
                Text = "Which of the following is NOT a valid REST API method?",
                Options = new List<string> { "GET", "POST", "UPDATE", "DELETE" },
                CorrectAnswer = 2 // UPDATE
            });
            questions.Add(new McqQuestion
            {
                Text = "What is the purpose of the 'static' keyword in Java?",
                Options = new List<string> { 
                    "To create a static website",
                    "To make a member belong to the class rather than instances",
                    "To prevent inheritance",
                    "To make a method asynchronous"
                },
                CorrectAnswer = 1 // To make a member belong to the class rather than instances
            });
            questions.Add(new McqQuestion
            {
                Text = "Which of the following is NOT a valid Git command?",
                Options = new List<string> { "git commit", "git push", "git save", "git pull" },
                CorrectAnswer = 2 // git save
            });
            questions.Add(new McqQuestion
            {
                Text = "What is the purpose of the 'interface' keyword in Java?",
                Options = new List<string> { 
                    "To create a user interface",
                    "To define a contract that classes must implement",
                    "To create a new class",
                    "To handle exceptions"
                },
                CorrectAnswer = 1 // To define a contract that classes must implement
            });
            questions.Add(new McqQuestion
            {
                Text = "Which design pattern is best suited for database connection pooling?",
                Options = new List<string> { 
                    "Observer Pattern",
                    "Factory Pattern",
                    "Singleton Pattern",
                    "Decorator Pattern"
                },
                CorrectAnswer = 2 // Singleton Pattern
            });

            // Add 2 Coding Questions
            questions.Add(new CodingQuestion
            {
                ProblemDescription = "Question 1:\n\n🧩 Problem Statement: Reverse a String\n\nDescription:\nGiven a string s, your task is to write a function that returns the reverse of the input string.\n\nThis problem tests your ability to manipulate strings and understand basic data structures.\n",
                InputSpecification = "A single string s (1 ≤ length of s ≤ 1000)\nThe string may contain:\n\nLowercase and uppercase English letters (a-z, A-Z)\n\nDigits (0-9)\n\nSpecial characters and whitespace",
                OutputSpecification = "Return the reversed version of the input string.\n\nFunction Signature:\n\ndef reverse_string(s: str) -> str:",
                Examples = new List<CodingExample>
                {
                    new CodingExample { Input = "s = \"hello123\"", Output = "\"321olleh\"" },
                    new CodingExample { Input = "s = \"OpenAI!\"", Output = "\"!IAnepO\"" }
                },
                InitialCode = "def reverse_string(s: str) -> str:\n    # Write your code here\n    pass"
            });
            questions.Add(new CodingQuestion
            {
                ProblemDescription = "Question 2:\n\n🧩 Problem Statement: Pyramid Sum\n\nDescription:\nAdam has a pyramid of numbers. The pyramid structure is formed by arranging the numbers in the following pattern:\n\n1\n2 1 2\n3 2 1 2 3\n4 3 2 1 2 3 4\n...\nN.......2 1 2.......N\n\nYour task is to help Adam find and return an integer value representing the sum of all the integers in the pyramid.\n\nThis problem tests your ability to work with patterns and mathematical sequences.\n",
                InputSpecification = "A single integer N (1 ≤ N ≤ 1000), representing the height of the pyramid.\n\nThe pyramid follows these rules:\n- The first row contains the number 1\n- Each subsequent row contains numbers in descending order from row number to 1, then ascending back to row number\n- The total number of elements in each row is (2 * row number - 1)",
                OutputSpecification = "Return an integer value representing the sum of all the integers in the pyramid.\n\nFunction Signature:\n\ndef calculate_pyramid_sum(n: int) -> int:",
                Examples = new List<CodingExample>
                {
                    new CodingExample { Input = "n = 3", Output = "17" },
                    new CodingExample { Input = "n = 4", Output = "36" }
                },
                InitialCode = "def calculate_pyramid_sum(n: int) -> int:\n    # Write your code here\n    pass"
            });

            // Initialize user answers - size should match the total number of questions
            userAnswers = new List<int>(new int[questions.Count]);

            // Initialize Sections for the sidebar
            Sections = new ObservableCollection<SectionSummary>
            {
                new SectionSummary
                {
                    SectionName = "Aptitude",
                    Questions = new ObservableCollection<QuestionSummary>()
                },
                new SectionSummary
                {
                    SectionName = "Technical",
                    Questions = new ObservableCollection<QuestionSummary>()
                },
                new SectionSummary
                {
                    SectionName = "Coding",
                    Questions = new ObservableCollection<QuestionSummary>()
                }
            };

            // Add questions to the sections
            for (int i = 0; i < 25; i++)
            {
                Sections[0].Questions.Add(new QuestionSummary { Number = i + 1, Status = QuestionStatus.NotVisited });
            }
            for (int i = 0; i < 25; i++)
            {
                Sections[1].Questions.Add(new QuestionSummary { Number = i + 1, Status = QuestionStatus.NotVisited });
            }
            for (int i = 0; i < 2; i++)
            { 
                Sections[2].Questions.Add(new QuestionSummary { Number = i + 1, Status = QuestionStatus.NotVisited });
            }

            currentQuestionIndex = 0;
            DisplayCurrentQuestion();
        }

        private void UpdateTimerForSection(int section)
        {
            if (examTimer != null && examTimer.IsEnabled)
            {
                examTimer.Stop();
            }

            switch (section)
            {
                case 1: // Aptitude
                    remainingTime = TimeSpan.FromMinutes(30); // Changed to 30 minutes
                    break;
                case 2: // Technical MCQs
                    remainingTime = TimeSpan.FromMinutes(30); // Changed to 30 minutes
                    break;
                case 3: // Coding Questions
                    remainingTime = TimeSpan.FromHours(1); // 1 hour for coding section
                    break;
            }

            examTimer.Start();
            // Format time to always show hours, even if zero
            timerText.Text = string.Format("{0:D2}:{1:D2}:{2:D2}", 
                (int)remainingTime.TotalHours,
                remainingTime.Minutes,
                remainingTime.Seconds);
        }

        private void ExamTimer_Tick(object sender, EventArgs e)
        {
            remainingTime = remainingTime.Subtract(TimeSpan.FromSeconds(1));
            // Format time to always show hours, even if zero
            timerText.Text = string.Format("{0:D2}:{1:D2}:{2:D2}", 
                (int)remainingTime.TotalHours,
                remainingTime.Minutes,
                remainingTime.Seconds);

            if (remainingTime.TotalSeconds <= 0)
            {
                examTimer.Stop();
                
                if (currentSection == 1) // Aptitude section
                {
                    // Disable all controls before showing break page
                    nextButton.IsEnabled = false;
                    previousButton.IsEnabled = false;
                    clearResponseButton.IsEnabled = false;
                    markForReviewButton.IsEnabled = false;

                    var breakPage = new BreakTimePage("aptitude");
                    breakPage.Closed += (s, args) =>
                    {
                        Console.WriteLine($"BreakPage Closed - DialogResult: {breakPage.DialogResult}");
                        
                        if (breakPage.DialogResult == true) // User qualified - proceed to next section
                        {
                            Console.WriteLine("User qualified - starting break page transition...");
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                try
                                {
                                    Console.WriteLine("Setting _isBreakTransition to true");
                                    _isBreakTransition = true; // Set flag to allow window operations
                                    
                                    Console.WriteLine("Updating section and timer");
                                    // Update section and timer
                    currentSection = 2;
                    UpdateTimerForSection(currentSection);
                                    currentQuestionIndex = 25;
                                    
                                    Console.WriteLine("Re-enabling controls");
                                    // Re-enable controls
                                    nextButton.IsEnabled = true;
                                    previousButton.IsEnabled = true;
                                    clearResponseButton.IsEnabled = true;
                                    markForReviewButton.IsEnabled = true;
                                    
                                    Console.WriteLine("Updating UI");
                                    // Then update the UI in sequence
                                    // Update sidebar visibility to show only current section
                                    UpdateSidebarVisibility();
                                    
                                    // Then update the question display
                    DisplayCurrentQuestion();
                                    
                                    // Finally scroll to the technical section
                                    Console.WriteLine("DEBUG: Transitioning to Technical section from Aptitude");
                                    ScrollSidebarToCurrentSection();

                                    Console.WriteLine("Showing exam window");
                                    // Show the exam window and bring it to front
                                    this.Show();
                                    this.Activate();
                                    this.Focus();
                                    
                                    Console.WriteLine("Setting up reset timer");
                                    // Reset the flag after a short delay
                                    var resetTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2000) };
                                    resetTimer.Tick += (timerSender, timerArgs) =>
                                    {
                                        Console.WriteLine("Resetting _isBreakTransition to false");
                                        resetTimer.Stop();
                                        _isBreakTransition = false;
                                    };
                                    resetTimer.Start();
                                    
                                    Console.WriteLine("Break page transition completed successfully");
                                }
                                catch (Exception ex)
                                {
                                    Console.WriteLine($"Error during break page transition: {ex.Message}");
                                    Console.WriteLine($"Stack trace: {ex.StackTrace}");
                                    MessageBox.Show("There was an error transitioning to the next section. Please contact the administrator.", 
                                        "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                                    _isBreakTransition = false; // Reset flag on error
                                }
                            }), DispatcherPriority.Normal);
                        }
                        else if (breakPage.DialogResult == false) // User not qualified - end exam
                        {
                            Console.WriteLine("User not qualified - ending exam session");
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                ShutdownApplication();
                            }), DispatcherPriority.Normal);
                        }
                        else
                        {
                            Console.WriteLine("Break page did not complete normally");
                        }
                    };

                    Console.WriteLine("Hiding exam window and showing break page");
                    // Hide the exam window
                    this.Hide();
                    
                    // Show break page
                    breakPage.Show();
                    breakPage.Activate();
                    breakPage.Focus();
                    
                    return;
                }
                else if (currentSection == 2) // Technical section
                {
                    // Disable all controls before showing break page
                    nextButton.IsEnabled = false;
                    previousButton.IsEnabled = false;
                    clearResponseButton.IsEnabled = false;
                    markForReviewButton.IsEnabled = false;

                    var breakPage = new BreakTimePage("technical");
                    breakPage.Closed += (s, args) =>
                    {
                        if (breakPage.DialogResult == true) // User qualified - proceed to next section
                        {
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                        try
                        {
                                    _isBreakTransition = true; // Set flag to allow window operations
                                    
                                    // Update section and timer
                                    currentSection = 3;
                                    UpdateTimerForSection(currentSection);
                                    currentQuestionIndex = 50;
                                    
                                    // Re-enable controls
                                    nextButton.IsEnabled = true;
                                    previousButton.IsEnabled = true;
                                    clearResponseButton.IsEnabled = true;
                                    markForReviewButton.IsEnabled = true;
                            
                                    // Then update the UI in sequence
                                    DisplayCurrentQuestion();
                            
                                    // Finally scroll to the coding section
                                    Console.WriteLine("DEBUG: Transitioning to Coding section from Technical");
                                    ScrollSidebarToCurrentSection();

                                    // Show the exam window again with fade-in effect
                                    ShowExamWindowWithFadeIn();
                        }
                        catch (Exception ex)
                        {
                                    Console.WriteLine($"Error during break page transition: {ex.Message}");
                                    MessageBox.Show("There was an error transitioning to the next section. Please contact the administrator.", 
                                        "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                                    _isBreakTransition = false; // Reset flag on error
                                }
                            }), DispatcherPriority.Normal);
                        }
                        else if (breakPage.DialogResult == false) // User not qualified - end exam
                        {
                            Console.WriteLine("User not qualified - ending exam session");
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                ShutdownApplication();
                            }), DispatcherPriority.Normal);
                        }
                    };

                    // Hide the exam window
                    this.Hide();
                    
                    // Show break page
                    breakPage.Show();
                    breakPage.Activate();
                    breakPage.Focus();
                    
                    return;
                }
                else // Coding section
                {
                    MessageBox.Show("Time's up! The exam will now end.", "Time Expired", MessageBoxButton.OK, MessageBoxImage.Information);
                    ShutdownApplication();
                }
            }
        }

        private void ScrollSidebarToCurrentSection()
        {
            // Use Dispatcher to ensure UI is updated
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                     // Force layout update first
                    questionSidebar.UpdateLayout();

                    // With the new dynamic sidebar, we just need to ensure the section is visible
                    // The sectionExpander should already be expanded and showing the current section
                    if (sectionExpander != null && sectionExpander.Visibility == Visibility.Visible)
                    {
                        Console.WriteLine($"DEBUG: Attempting to scroll to current section {currentSection}");
                        sectionExpander.BringIntoView();
                        Console.WriteLine($"DEBUG: BringIntoView called for current section");
                    }
                    else
                    {
                        Console.WriteLine($"DEBUG: Section expander is not visible, skipping scroll");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"DEBUG: Error in ScrollSidebarToCurrentSection - {ex.Message}");
                }
            }), DispatcherPriority.Loaded);
        }

        // Helper method to find a child of a specific type
        private static T FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                
                var result = (child as T) ?? FindVisualChild<T>(child);
                if (result != null) return result;
            }
            return null;
        }

        private void ForceRefreshSubmitButton()
        {
            // Force refresh the submit button state
            if (currentQuestionIndex == questions.Count - 1 || currentQuestionIndex == 51)
            {
                submitButton.Visibility = Visibility.Visible;
                submitButton.IsEnabled = true;
                Console.WriteLine($"DEBUG: ForceRefreshSubmitButton - Submit button forced visible and enabled");
            }
            else
            {
                submitButton.Visibility = Visibility.Collapsed;
                Console.WriteLine($"DEBUG: ForceRefreshSubmitButton - Submit button forced hidden");
            }
        }

        private void DisplayCurrentQuestion()
        {
            Console.WriteLine($"DEBUG: DisplayCurrentQuestion - ENTRY - currentQuestionIndex = {currentQuestionIndex}, currentSection = {currentSection}");

            // Calculate the section-specific question number
            int sectionQuestionNumber = currentQuestionIndex + 1;
            if (currentQuestionIndex >= 25 && currentQuestionIndex < 50)
            {
                sectionQuestionNumber = currentQuestionIndex - 24; // Technical section starts from 1
            }
            else if (currentQuestionIndex >= 50)
            {
                sectionQuestionNumber = currentQuestionIndex - 49; // Coding section starts from 1
            }

            // Update the question number display and section header
            if (currentQuestionIndex < 25)
            {
                sectionHeaderText.Text = "Aptitude Section";
                questionNumberText.Text = $"Question {sectionQuestionNumber} of 25";
                if (currentSection != 1)
                {
                    currentSection = 1;
                    Console.WriteLine("DEBUG: Switching to Aptitude section");
                    UpdateSidebarVisibility();
                    ScrollSidebarToCurrentSection();
                }
            }
            else if (currentQuestionIndex < 50)
            {
                sectionHeaderText.Text = "Technical Section";
                questionNumberText.Text = $"Question {sectionQuestionNumber} of 25";
                if (currentSection != 2)
                {
                    currentSection = 2;
                    Console.WriteLine("DEBUG: Switching to Technical section");
                    UpdateSidebarVisibility();
                    ScrollSidebarToCurrentSection();
                }
            }
            else
            {
                sectionHeaderText.Text = "Coding Section";
                questionNumberText.Text = $"Question {sectionQuestionNumber} of 2";
                if (currentSection != 3)
                {
                    currentSection = 3;
                    Console.WriteLine("DEBUG: Switching to Coding section");
                    UpdateSidebarVisibility();
                    ScrollSidebarToCurrentSection();
                }
            }

            // Check if we're at the last question of a section
            bool isLastQuestionOfSection = (currentQuestionIndex == 24) || // Last question of Aptitude
                                         (currentQuestionIndex == 49) || // Last question of Technical
                                         (currentQuestionIndex == 51);   // Last question of Coding

            // Update navigation buttons
            previousButton.Visibility = (currentQuestionIndex == 0 || 
                                       currentQuestionIndex == 25 || 
                                       currentQuestionIndex == 50) ? 
                                      Visibility.Collapsed : Visibility.Visible;

            if (isLastQuestionOfSection)
            {
                nextButton.Content = "Submit Section";
            }
            else
            {
                nextButton.Content = "Save & Next";
            }
            nextButton.Visibility = Visibility.Visible;

            // Check the type of the current question and display the appropriate UI
            if (questions[currentQuestionIndex] is McqQuestion mcqQuestion)
            {
                // Show MCQ UI and hide Coding Question UI
                mcqQuestionContent.Visibility = Visibility.Visible;
                codingSectionContainer.Visibility = Visibility.Collapsed;
                sidebarToggleButton.Visibility = Visibility.Collapsed;
                questionSidebar.Visibility = Visibility.Visible;
                
                // Reset sidebar column width for MCQ section
                var grid = (Grid)questionSidebar.Parent;
                grid.ColumnDefinitions[2].Width = new GridLength(300);

                // Populate MCQ UI elements
                questionText.Text = mcqQuestion.Text;

                // Clear previous selections
                optionA.IsChecked = false;
                optionB.IsChecked = false;
                optionC.IsChecked = false;
                optionD.IsChecked = false;

                // Set the saved answer if any
                if (userAnswers[currentQuestionIndex] > 0)
                {
                    switch (userAnswers[currentQuestionIndex])
                    {
                        case 1:
                            optionA.IsChecked = true;
                            break;
                        case 2:
                            optionB.IsChecked = true;
                            break;
                        case 3:
                            optionC.IsChecked = true;
                            break;
                        case 4:
                            optionD.IsChecked = true;
                            break;
                    }
                }

                // Update options text
                optionA.Content = mcqQuestion.Options[0];
                optionB.Content = mcqQuestion.Options[1];
                optionC.Content = mcqQuestion.Options[2];
                optionD.Content = mcqQuestion.Options[3];

                // Update mark for review button state
                var currentSectionSummary = Sections.FirstOrDefault(s => s.Questions.Any(q => q.Number == sectionQuestionNumber));
                if(currentSectionSummary != null)
                {
                    var questionSummary = currentSectionSummary.Questions.FirstOrDefault(q => q.Number == sectionQuestionNumber);
                    if(questionSummary != null)
                    {                        
                        markForReviewButton.IsChecked = questionSummary.IsMarkedForReview;
                    }
                }

                // Ensure MCQ specific buttons are visible
                clearResponseButton.Visibility = Visibility.Visible;
            }
            else if (questions[currentQuestionIndex] is CodingQuestion codingQuestion)
            {
                // Show Coding Question UI and hide MCQ UI
                mcqQuestionContent.Visibility = Visibility.Collapsed;
                codingSectionContainer.Visibility = Visibility.Visible;
                codingQuestionContent.Visibility = Visibility.Visible;
                sidebarToggleButton.Visibility = Visibility.Visible;
                questionSidebar.Visibility = Visibility.Visible;
                
                // Load the coding question into the user control
                codingQuestionContent.LoadQuestion(codingQuestion);
                
                // Initially collapse sidebar in coding section
                var grid = (Grid)questionSidebar.Parent;
                grid.ColumnDefinitions[2].Width = new GridLength(0);
                grid.ColumnDefinitions[1].Width = new GridLength(20);

                // Hide MCQ specific buttons
                clearResponseButton.Visibility = Visibility.Collapsed;
            }

            // Ensure footer is always visible
            footerGrid.Visibility = Visibility.Visible;

            // Reset scroll position for the question based on type
            if (currentQuestionIndex < 25) // Aptitude Section
            {
                bool isMultiLineQuestion = currentQuestionIndex == 13 || // Question 14 (Statement and Conclusions)
                                         (currentQuestionIndex >= 20 && currentQuestionIndex <= 24); // Data Interpretation questions
                
                if (isMultiLineQuestion)
                {
                    questionScrollViewer.ScrollToTop();
                    questionScrollViewer.ScrollToVerticalOffset(0);
                }
                else
                {
                    questionScrollViewer.ScrollToLeftEnd();
                    questionScrollViewer.ScrollToHorizontalOffset(0);
                }
            }
            else // Technical Section
            {
                questionScrollViewer.ScrollToLeftEnd();
                questionScrollViewer.ScrollToHorizontalOffset(0);
            }

            Console.WriteLine($"DEBUG: DisplayCurrentQuestion - EXIT - currentQuestionIndex = {currentQuestionIndex}, currentSection = {currentSection}");
        }

        private void SaveCurrentAnswer()
        {
            if (sectionPanel.ItemsSource is IEnumerable<SectionViewModel> sectionVMs)
            {
                var sectionVM = sectionVMs.FirstOrDefault();
                if (sectionVM != null)
                {
                int sectionQuestionNumber = currentQuestionIndex + 1;
                    if (currentSection == 2) sectionQuestionNumber = currentQuestionIndex - 24;
                    if (currentSection == 3) sectionQuestionNumber = currentQuestionIndex - 49;
                    if (sectionQuestionNumber >= 1 && sectionQuestionNumber <= sectionVM.Questions.Count)
                {
                        sectionVM.Questions[sectionQuestionNumber - 1].Status =
                        userAnswers[currentQuestionIndex] != 0 ? QuestionStatus.Answered : QuestionStatus.NotAnswered;
                        sectionPanel.Items.Refresh();
            }
                }
            }
        }

        private void MarkForReviewButton_Click(object sender, RoutedEventArgs e)
        {
            if (sectionPanel.ItemsSource is IEnumerable<SectionViewModel> sectionVMs)
            {
                var sectionVM = sectionVMs.FirstOrDefault();
                if (sectionVM != null)
                {
            int sectionQuestionNumber = currentQuestionIndex + 1;
                    if (currentSection == 2) sectionQuestionNumber = currentQuestionIndex - 24;
                    if (currentSection == 3) sectionQuestionNumber = currentQuestionIndex - 49;
                    if (sectionQuestionNumber >= 1 && sectionQuestionNumber <= sectionVM.Questions.Count)
                    {
                        sectionVM.Questions[sectionQuestionNumber - 1].IsMarkedForReview = markForReviewButton.IsChecked == true;
                        sectionPanel.Items.Refresh();
                    }
                }
            }
        }

        private void PreviousButton_Click(object sender, RoutedEventArgs e)
        {
            if (currentQuestionIndex > 0)
            {
                SaveCurrentAnswer(); // Save answer regardless of question type
                Console.WriteLine($"DEBUG: PreviousButton_Click - currentQuestionIndex = {currentQuestionIndex}, currentSection = {currentSection}");

                // Prevent navigation back to aptitude section if in technical section
                if (currentSection == 2 && currentQuestionIndex <= 25)
                {
                    MessageBox.Show(
                        "You cannot go back to the Aptitude section once you have entered the Technical section.",
                        "Navigation Restricted",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }

                // Prevent navigation back to technical section if in coding section
                if (currentSection == 3 && currentQuestionIndex <= 49)
                {
                    MessageBox.Show(
                        "You cannot go back to the Technical section once you have entered the Coding section.",
                        "Navigation Restricted",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }

                // Handle navigation within coding section
                if (currentSection == 3)
                {
                    if (currentQuestionIndex == 51) // If at second coding question
                    {
                        currentQuestionIndex = 50; // Move to first coding question
                        DisplayCurrentQuestion();
                    }
                    return;
                }

                currentQuestionIndex--;
                // Determine the correct section after moving back
                if (currentQuestionIndex < 25)
                {
                    currentSection = 1;
                }
                else if (currentQuestionIndex < 50)
                {
                    currentSection = 2;
                }
                else
                {
                    currentSection = 3;
                }
                DisplayCurrentQuestion();
                
                // Force refresh submit button state after navigation
                ForceRefreshSubmitButton();
            }
        }

        private void HandleCodingNavigation()
        {
            Console.WriteLine($"DEBUG: HandleCodingNavigation - currentQuestionIndex = {currentQuestionIndex}");
            
            // When in coding section, just display the current question
            DisplayCurrentQuestion();
            
            // Only show completion message at the end of second coding question
            if (currentQuestionIndex == 51) // Second coding question
            {
                var result = MessageBox.Show(
                    "You have completed all coding questions. Would you like to submit the exam?",
                    "Complete",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.Yes)
                {
                    // Disable the submit button to prevent multiple clicks
                    submitButton.IsEnabled = false;
                    
                    // Stop timer and camera
                    if (examTimer != null && examTimer.IsEnabled)
                    {
                        examTimer.Stop();
                    }
                    StopCamera();
                    
                    // Show congratulations message
                    MessageBox.Show(
                        "Congratulations! You have successfully completed the first round.",
                        "Exam Complete",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    
                    // Signal that we're ready for application shutdown
                    this.PrepareForApplicationShutdown();
                    
                    // Use timer-based shutdown for consistency
                    var shutdownTimer = new DispatcherTimer();
                    shutdownTimer.Interval = TimeSpan.FromMilliseconds(100);
                    shutdownTimer.Tick += (s, args) =>
                    {
                        shutdownTimer.Stop();
                        try
                        {
                            // Stop timer and camera
                            if (examTimer != null && examTimer.IsEnabled)
                            {
                                examTimer.Stop();
                            }
                            StopCamera();
                            
                            // Force application shutdown
                            Application.Current.Shutdown();
                            
                            // If that doesn't work, force exit
                            Environment.Exit(0);
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"DEBUG: Timer-based shutdown failed: {ex.Message}");
                            Environment.Exit(0);
                        }
                    };
                    shutdownTimer.Start();
                }
            }
        }

        private void NextButton_Click(object sender, RoutedEventArgs e)
        {
            SaveCurrentAnswer();
            
            Console.WriteLine($"DEBUG: NextButton_Click - currentQuestionIndex = {currentQuestionIndex}, currentSection = {currentSection}");

            // Handle Aptitude section (indices 0-24)
            if (currentQuestionIndex == 24)
            {
                // Show confirmation dialog first
                var result = MessageBox.Show(
                    "You have completed the Aptitude section. Are you sure you want to end this section and proceed?\n\n" +
                    "IMPORTANT: Once you proceed, you cannot return to the Aptitude section. Please ensure you have answered all questions before continuing.",
                    "Section Complete",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.No)
                {
                    return; // Stay on current question if user is not ready
                }

                // Disable all controls before showing break page
                nextButton.IsEnabled = false;
                previousButton.IsEnabled = false;
                clearResponseButton.IsEnabled = false;
                markForReviewButton.IsEnabled = false;

                // Set break transition flag
                _isBreakTransition = true;
                
                // Hide the exam window with fade-out effect
                HideExamWindowWithFadeOut(() =>
                {
                    // Use Dispatcher to ensure smooth transition
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        var breakPage = new BreakTimePage("aptitude");
                        
                        // Show the break page as a modal dialog
                        breakPage.ShowDialog();
                        
                        // After break page closes, update the exam
                        if (breakPage.DialogResult == true) // User qualified - proceed to next section
            {
                            // Update section and timer
                            currentSection = 2;
                            UpdateTimerForSection(currentSection);
                            currentQuestionIndex = 25;
                            
                            // Re-enable controls
                            nextButton.IsEnabled = true;
                            previousButton.IsEnabled = true;
                            clearResponseButton.IsEnabled = true;
                            markForReviewButton.IsEnabled = true;
                            
                            // Update the UI
                            UpdateSidebarVisibility();
                    DisplayCurrentQuestion();
                            ScrollSidebarToCurrentSection();

                            // Show the exam window again with fade-in effect
                            ShowExamWindowWithFadeIn();
                }
                        else if (breakPage.DialogResult == false) // User not qualified - end exam
                        {
                            MessageBox.Show("You did not meet the qualification criteria for the next section. Your exam session will now end.", 
                                "Exam Session Ended", MessageBoxButton.OK, MessageBoxImage.Information);
                            ShutdownApplication();
                }
                        else
                        {
                            // If break didn't complete normally, show the exam window again
                            ShowExamWindowWithFadeIn();
                        }
                        
                        // Reset break transition flag
                        _isBreakTransition = false;
                    }), DispatcherPriority.Normal);
                });
                

            }

            // Handle Technical section (indices 25-49)
            if (currentQuestionIndex == 49)
                {
                // Show confirmation dialog first
                    var result = MessageBox.Show(
                    "You have completed the Technical section. Are you sure you want to end this section and proceed?\n\n" +
                    "IMPORTANT: Once you proceed, you cannot return to the Technical section. Please ensure you have answered all questions before continuing.",
                    "Section Complete",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.No)
                {
                    return; // Stay on current question if user is not ready
                }

                // Disable all controls before showing break page
                nextButton.IsEnabled = false;
                previousButton.IsEnabled = false;
                clearResponseButton.IsEnabled = false;
                markForReviewButton.IsEnabled = false;

                // Set break transition flag
                _isBreakTransition = true;
                
                // Hide the exam window with fade-out effect
                HideExamWindowWithFadeOut(() =>
                {
                    // Use Dispatcher to ensure smooth transition
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        var breakPage = new BreakTimePage("technical");
                        
                        // Show the break page as a modal dialog
                        breakPage.ShowDialog();
                        
                        // After break page closes, update the exam
                        if (breakPage.DialogResult == true) // User qualified - proceed to next section
                        {
                            // Update section and timer
                            currentSection = 3;
                            UpdateTimerForSection(currentSection);
                            currentQuestionIndex = 50;
                            
                            // Re-enable controls
                            nextButton.IsEnabled = true;
                            previousButton.IsEnabled = true;
                            clearResponseButton.IsEnabled = true;
                            markForReviewButton.IsEnabled = true;
                            
                            // Update sidebar visibility to show only current section
                            UpdateSidebarVisibility();
                            
                            // Update the UI
                            DisplayCurrentQuestion();
                            ScrollSidebarToCurrentSection();

                            // Show the exam window again with fade-in effect
                            ShowExamWindowWithFadeIn();
                        }
                        else if (breakPage.DialogResult == false) // User not qualified - end exam
                        {
                            Console.WriteLine("User not qualified - ending exam session");
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                ShutdownApplication();
                            }), DispatcherPriority.Normal);
                        }
                        else
                        {
                            // If break didn't complete normally, show the exam window again
                            ShowExamWindowWithFadeIn();
                        }
                        
                        // Reset break transition flag
                        _isBreakTransition = false;
                    }), DispatcherPriority.Normal);
                });
                
                return;
            }

            // Handle Coding section completion (question 51 - last question)
            if (currentQuestionIndex == 51)
            {
                // Show confirmation dialog for final submission
                var result = MessageBox.Show(
                    "You have completed all sections of the exam. Are you sure you want to submit your final answers?\n\n" +
                    "Note: Once you submit, you cannot return to any section.",
                    "Final Submission",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);

                    if (result == MessageBoxResult.Yes)
                    {
                        // Disable the submit button to prevent multiple clicks
                        submitButton.IsEnabled = false;
                        
                        // Stop timer and camera
                        if (examTimer != null && examTimer.IsEnabled)
                        {
                            examTimer.Stop();
                        }
                        StopCamera();
                        
                        // Show congratulations message
                        MessageBox.Show(
                        "Congratulations! You have successfully completed the exam.",
                            "Exam Complete",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                        
                        // Signal that we're ready for application shutdown
                        this.PrepareForApplicationShutdown();
                        
                        // Use timer-based shutdown for consistency
                        var shutdownTimer = new DispatcherTimer();
                        shutdownTimer.Interval = TimeSpan.FromMilliseconds(100);
                        shutdownTimer.Tick += (s, args) =>
                        {
                            shutdownTimer.Stop();
                            try
                            {
                                // Stop timer and camera
                                if (examTimer != null && examTimer.IsEnabled)
                                {
                                    examTimer.Stop();
                                }
                                StopCamera();
                                
                                // Force application shutdown
                                Application.Current.Shutdown();
                                
                                // If that doesn't work, force exit
                                Environment.Exit(0);
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"DEBUG: Timer-based shutdown failed: {ex.Message}");
                                Environment.Exit(0);
                            }
                        };
                        shutdownTimer.Start();
                    }
                
                return;
            }

            // Regular navigation within sections
            if (currentQuestionIndex < questions.Count - 1)
                {
                    currentQuestionIndex++;
                    DisplayCurrentQuestion();
            }
        }

        private void DisableAllControls()
        {
            submitButton.IsEnabled = false;
            nextButton.IsEnabled = false;
            previousButton.IsEnabled = false;
            markForReviewButton.IsEnabled = false;
            clearResponseButton.IsEnabled = false;
            
            // Disable all question navigation buttons
            foreach (var section in Sections)
            {
                foreach (var question in section.Questions)
                {
                    question.IsEnabled = false;
                }
            }
        }

        private void ResetSubmitState()
        {
            lock (_submitLock)
            {
                _isSubmitting = false;
            }
            
            submitButton.IsEnabled = true;
            nextButton.IsEnabled = true;
            previousButton.IsEnabled = true;
            markForReviewButton.IsEnabled = true;
            clearResponseButton.IsEnabled = true;
            
            // Re-enable all question navigation buttons
            foreach (var section in Sections)
            {
                foreach (var question in section.Questions)
                {
                    question.IsEnabled = true;
                }
            }
        }

        private void SubmitButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Console.WriteLine("DEBUG: SubmitButton_Click - START");
                
                // Disable the submit button immediately to prevent double-clicks
                submitButton.IsEnabled = false;
                
                // Show confirmation dialog
                var result = MessageBox.Show(
                    "Are you sure you want to submit your exam? You cannot go back once submitted.",
                    "Confirm Submission",
                    MessageBoxButton.OKCancel,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.OK)
                {
                    Console.WriteLine("DEBUG: SubmitButton_Click - User confirmed submission");
                    
                    // Set submitting flag to prevent unwanted message boxes
                    lock (_submitLock)
                    {
                        _isSubmitting = true;
                    }
                
                    // Show completion message
                    MessageBox.Show(
                        "Congratulations! You have completed the exam.",
                        "Exam Completed",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    
                    Console.WriteLine("DEBUG: SubmitButton_Click - About to exit application");
                
                    // Stop timer and camera immediately
                            if (examTimer != null && examTimer.IsEnabled)
                            {
                                examTimer.Stop();
                            }
                            StopCamera();
                            
                    // Force immediate shutdown without timer delay
                    Console.WriteLine("DEBUG: SubmitButton_Click - Calling Environment.Exit(0)");
                            Environment.Exit(0);
                }
                else
                {
                    // Re-enable the submit button if user cancels
                    submitButton.IsEnabled = true;
                    Console.WriteLine("DEBUG: SubmitButton_Click - User cancelled submission");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"DEBUG: SubmitButton_Click - Error: {ex.Message}");
                // Re-enable the submit button in case of error
                submitButton.IsEnabled = true;
                
                // Show error message to user
                MessageBox.Show(
                    "An error occurred while submitting the exam. Please try again.",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void ExitButton_Click(object sender, RoutedEventArgs e)
        {
            if (adminPasswordBox.Password == "admin123")
            {
                try
                {
                    // Stop timer and camera immediately
                            if (examTimer != null && examTimer.IsEnabled)
                            {
                                examTimer.Stop();
                            }
                            StopCamera();
                            
                    // Force immediate shutdown
                    Console.WriteLine("DEBUG: ExitButton_Click - Calling Environment.Exit(0)");
                            Environment.Exit(0);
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



        private void ClearResponseButton_Click(object sender, RoutedEventArgs e)
        {
            // Clear the user's answer
            userAnswers[currentQuestionIndex] = 0;
            if (sectionPanel.ItemsSource is IEnumerable<SectionViewModel> sectionVMs)
            {
                var sectionVM = sectionVMs.FirstOrDefault();
                if (sectionVM != null)
                {
                    int sectionQuestionNumber = currentQuestionIndex + 1;
                    if (currentSection == 2) sectionQuestionNumber = currentQuestionIndex - 24;
                    if (currentSection == 3) sectionQuestionNumber = currentQuestionIndex - 49;
                    if (sectionQuestionNumber >= 1 && sectionQuestionNumber <= sectionVM.Questions.Count)
                    {
                        sectionVM.Questions[sectionQuestionNumber - 1].Status = QuestionStatus.NotAnswered;
                        sectionPanel.Items.Refresh();
                    }
                }
            }
        }

        private void ExamPage_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // Skip keyboard handling during break transitions
            if (_isBreakTransition)
            {
                return;
            }

            // Block common shortcuts
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control ||
                (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt ||
                (Keyboard.Modifiers & ModifierKeys.Windows) == ModifierKeys.Windows)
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

        // Add this static method to stop any running camera
        public static void StopAnyCamera()
        {
            foreach (Window win in Application.Current.Windows)
            {
                if (win is ExamPage ep && ep.videoSource != null && ep.videoSource.IsRunning)
                {
                    ep.videoSource.SignalToStop();
                    ep.videoSource.WaitForStop();
                    ep.videoSource = null;
                }
            }
        }

        private void QuestionButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.DataContext is QuestionViewModel question)
            {
                int clickedSection = question.SectionIndex; // Use the new property
                int current = currentSection; // 1 = Aptitude, 2 = Technical, 3 = Coding

                if (clickedSection < current)
                {
                    MessageBox.Show("You cannot go back to the previous section once you have entered the next section.", "Navigation Restricted", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                else if (clickedSection > current)
                {
                    MessageBox.Show("You must complete the current section before moving to the next section.", "Navigation Restricted", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // Allow navigation within current section
                // Calculate the actual index in the questions list
                int actualIndex = 0;
                if (clickedSection == 1)
                    actualIndex = question.Number - 1;
                else if (clickedSection == 2)
                    actualIndex = 25 + (question.Number - 1);
                else if (clickedSection == 3)
                    actualIndex = 50 + (question.Number - 1);

                SaveCurrentAnswer();
                currentQuestionIndex = actualIndex;
                currentSection = clickedSection;
                DisplayCurrentQuestion();
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string name)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        private void SidebarToggleButton_Click(object sender, RoutedEventArgs e)
        {
            var grid = (Grid)((Button)sender).Parent;
            var sidebarColumn = grid.ColumnDefinitions[2];

            if (sidebarColumn.Width.Value == 0)
            {
                // Expand sidebar
                sidebarColumn.Width = new GridLength(300);
                toggleArrow.Data = Geometry.Parse("M 0,0 L 8,8 L 0,16 Z");
            }
            else
            {
                // Collapse sidebar
                sidebarColumn.Width = new GridLength(0);
                toggleArrow.Data = Geometry.Parse("M 0,8 L 8,0 L 16,8 Z");
            }
        }



        // Add this method to help with debugging
        private void LogCurrentState()
        {
            Console.WriteLine($"LogCurrentState: Current question index: {currentQuestionIndex}");
            Console.WriteLine($"LogCurrentState: Current section: {currentSection}");
            Console.WriteLine($"LogCurrentState: Application main window: {Application.Current.MainWindow?.GetType().Name}");
        }

        private void VerifySidebarState()
        {
            Console.WriteLine("=== SIDEBAR STATE VERIFICATION ===");
            Console.WriteLine($"Current Section: {currentSection}");
            Console.WriteLine($"Section Expander - Visibility: {sectionExpander.Visibility}, IsExpanded: {sectionExpander.IsExpanded}, ItemsSource: {(sectionPanel.ItemsSource != null ? "Set" : "Null")}");
            Console.WriteLine($"Sidebar Header: {SidebarHeader}");
            Console.WriteLine("=== END VERIFICATION ===");
        }

        private void RefreshSidebarSections()
        {
            // Ensure the sidebar sections are properly initialized and visible
            if (Sections != null && Sections.Count >= 3)
            {
                // Refresh the sidebar to ensure it's visible
                questionSidebar.UpdateLayout();
                
                // Force refresh of the sections
                foreach (var section in Sections)
                {
                    if (section.Questions != null)
                    {
                        section.Questions.Clear();
                    }
                }
                
                // Re-add questions to the sections
                for (int i = 0; i < 25; i++)
                {
                    Sections[0].Questions.Add(new QuestionSummary { Number = i + 1, Status = QuestionStatus.NotVisited });
                }
                for (int i = 0; i < 25; i++)
                {
                    Sections[1].Questions.Add(new QuestionSummary { Number = i + 1, Status = QuestionStatus.NotVisited });
                }
                for (int i = 0; i < 2; i++)
                { 
                    Sections[2].Questions.Add(new QuestionSummary { Number = i + 1, Status = QuestionStatus.NotVisited });
                }
            }
            
            // Always update sidebar visibility after refreshing
            UpdateSidebarVisibility();
        }

        private void UpdateSidebarVisibility()
        {
            SectionViewModel currentSectionVM = null;
            string header = "";

            switch (currentSection)
            {
                case 1:
                    currentSectionVM = new SectionViewModel
                    {
                        SectionName = "Aptitude Questions",
                        SectionIndex = 1,
                        Questions = Enumerable.Range(1, 25).Select(i => new QuestionViewModel
                        {
                            Number = i,
                            Status = QuestionStatus.NotVisited,
                            SectionIndex = 1
                        }).ToList()
                    };
                    header = "Section 1: Aptitude";
                    break;
                case 2:
                    currentSectionVM = new SectionViewModel
                    {
                        SectionName = "Technical Questions",
                        SectionIndex = 2,
                        Questions = Enumerable.Range(1, 25).Select(i => new QuestionViewModel
                        {
                            Number = i,
                            Status = QuestionStatus.NotVisited,
                            SectionIndex = 2
                        }).ToList()
                    };
                    header = "Section 2: Technical";
                    break;
                case 3:
                    currentSectionVM = new SectionViewModel
                    {
                        SectionName = "Coding Questions",
                        SectionIndex = 3,
                        Questions = Enumerable.Range(1, 2).Select(i => new QuestionViewModel
                        {
                            Number = i,
                            Status = QuestionStatus.NotVisited,
                            SectionIndex = 3
                        }).ToList()
                    };
                    header = "Section 3: Coding";
                    break;
            }

            sectionPanel.ItemsSource = new[] { currentSectionVM };
            SidebarHeader = header;
            OnPropertyChanged(nameof(SidebarHeader));
        }

        private void ShowExamWindowWithFadeIn()
        {
            // Set initial opacity to 0
            this.Opacity = 0.0;
            
            // Show the window
            this.Show();
            this.Activate();
            this.Focus();
            
            // Create fade-in animation
            var fadeIn = new System.Windows.Media.Animation.DoubleAnimation
            {
                From = 0.0,
                To = 1.0,
                Duration = TimeSpan.FromMilliseconds(300)
            };
            
            this.BeginAnimation(OpacityProperty, fadeIn);
        }

        private void HideExamWindowWithFadeOut(Action onComplete = null)
        {
            // Create fade-out animation
            var fadeOut = new System.Windows.Media.Animation.DoubleAnimation
            {
                From = 1.0,
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(200)
            };
            
            fadeOut.Completed += (s, e) =>
            {
                this.Hide();
                onComplete?.Invoke();
            };
            
            this.BeginAnimation(OpacityProperty, fadeOut);
        }
    }

    // Base class for all question types
    public class QuestionBase
    {
        // Common properties if any, e.g., question number, status, etc.
        // For now, just serves as a common base.
    }

    // Renamed from original Question class for MCQs
    public class McqQuestion : QuestionBase
    {
        public string Text { get; set; }
        public List<string> Options { get; set; }
        public int CorrectAnswer { get; set; } // 0-based index
    }

    // Coding question class already created, just ensuring it inherits from QuestionBase
    // public class CodingQuestion : QuestionBase
    // { ... existing code ... }

    public class SectionSummary
    {
        public string SectionName { get; set; }
        public ObservableCollection<QuestionSummary> Questions { get; set; }
    }

    public class QuestionSummary : INotifyPropertyChanged
    {
        private bool _isEnabled = true;
        private bool _isMarkedForReview;
        private bool _isAnswered;
        private int _number;
        private QuestionStatus _status;

        public int Number
        {
            get => _number;
            set
            {
                _number = value;
                OnPropertyChanged(nameof(Number));
            }
        }

        public bool IsEnabled
        {
            get => _isEnabled;
            set
            {
                _isEnabled = value;
                OnPropertyChanged(nameof(IsEnabled));
            }
        }

        public bool IsMarkedForReview
        {
            get => _isMarkedForReview;
            set
            {
                _isMarkedForReview = value;
                OnPropertyChanged(nameof(IsMarkedForReview));
            }
        }

        public bool IsAnswered
        {
            get => _isAnswered;
            set
            {
                _isAnswered = value;
                OnPropertyChanged(nameof(IsAnswered));
            }
        }

        public QuestionStatus Status
        {
            get => _status;
            set
            {
                _status = value;
                OnPropertyChanged(nameof(Status));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string name)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public enum QuestionStatus
    {
        NotVisited,
        NotAnswered,
        Answered,
        MarkedForReview
    }

    // Simple RelayCommand implementation
    public class RelayCommand<T> : ICommand
    {
        private readonly Action<T> _execute;
        private readonly Predicate<T> _canExecute;
        public RelayCommand(Action<T> execute, Predicate<T> canExecute = null)
        {
            _execute = execute;
            _canExecute = canExecute;
        }
        public bool CanExecute(object parameter) => _canExecute == null || _canExecute((T)parameter);
        public void Execute(object parameter) => _execute((T)parameter);
        public event EventHandler CanExecuteChanged { add { } remove { } }
    }

    public class QuestionStatusToBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is QuestionStatus status)
            {
                switch (status)
                {
                    case QuestionStatus.NotVisited:
                        return new SolidColorBrush(System.Windows.Media.Colors.White);
                    case QuestionStatus.NotAnswered:
                        return new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#D32F2F"));
                    case QuestionStatus.Answered:
                        return new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#388E3C"));
                    default:
                        return new SolidColorBrush(System.Windows.Media.Colors.Gray);
                }
            }
            return new SolidColorBrush(System.Windows.Media.Colors.Gray);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class BooleanToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return (bool)value ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return (Visibility)value == Visibility.Visible;
        }
    }

    public class SectionViewModel
    {
        public string SectionName { get; set; }
        public int SectionIndex { get; set; } // 1 = Aptitude, 2 = Technical, 3 = Coding
        public List<QuestionViewModel> Questions { get; set; }
    }

    public class QuestionViewModel
    {
        public int Number { get; set; }
        public QuestionStatus Status { get; set; }
        public bool IsMarkedForReview { get; set; }
        public int SectionIndex { get; set; } // Add this!
    }
} 
