using Newtonsoft.Json;

namespace CluedIn.ExternalSearch.Providers.Bregg.Models
{
    public class HistoricalName
    {
        [JsonProperty("navn")]
        public string Name { get; set; }

        [JsonProperty("fraDato")]
        public string FromDate { get; set; }

        [JsonProperty("tilDato")]
        public string ToDate { get; set; }
    }
}
