namespace LiveView.Core.Services
{
    public static class Json
    {
        public static T Deserialize<T>(string jsonText)
        {
            return System.Text.Json.JsonSerializer.Deserialize<T>(jsonText);
        }
    }
}
