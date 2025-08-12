using Newtonsoft.Json;

namespace ExamLauncher.Models
{
    public class Round1Status
    {
        [JsonProperty("user_id")]
        public string UserId { get; set; }

        [JsonProperty("round_1")]
        public Round1Details Round1 { get; set; }

        [JsonProperty("round_2")]
        public object Round2 { get; set; }

        [JsonProperty("exam_slot")]
        public object ExamSlot { get; set; }
    }

    public class Round1Details
    {
        [JsonProperty("status")]
        public string Status { get; set; }

        [JsonProperty("status_overall")]
        public string StatusOverall { get; set; }

        [JsonProperty("aptitude")]
        public object Aptitude { get; set; }

        [JsonProperty("aptitude_status")]
        public string AptitudeStatus { get; set; }

        [JsonProperty("technical")]
        public object Technical { get; set; }

        [JsonProperty("technical_status")]
        public string TechnicalStatus { get; set; }

        [JsonProperty("coding")]
        public object Coding { get; set; }

        [JsonProperty("coding_status")]
        public string CodingStatus { get; set; }
    }
} 