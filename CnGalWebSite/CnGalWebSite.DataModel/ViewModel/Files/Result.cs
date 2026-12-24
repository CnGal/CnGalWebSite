using System.Text.Json.Serialization;

namespace CnGalWebSite.DataModel.Model
{
    public class Result
    {
        public bool Successful { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string Code { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string Outcome { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public System.Collections.Generic.Dictionary<Operation, string> Outcomes { get; set; }
        public string Error { get; set; }
    }
    public class UploadImageResult
    {
        public int code { get; set; }
        public string message { get; set; }
        public string url { get; set; }
    }
}
