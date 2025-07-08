using System.Collections.Generic;

namespace SafeExamBrowser
{
    public class CodingExample
    {
        public string Input { get; set; }
        public string Output { get; set; }
    }

    public class CodingQuestion : QuestionBase
    {
        public string ProblemDescription { get; set; }
        public string InputSpecification { get; set; }
        public string OutputSpecification { get; set; }
        public List<CodingExample> Examples { get; set; }
        public string InitialCode { get; set; }
    }
} 