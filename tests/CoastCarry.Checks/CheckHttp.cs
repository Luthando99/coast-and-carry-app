using System.Net.Http.Json;

internal static class CheckHttp
{
    public static async Task<int> Get(HttpClient client, string url)
    {
        using var result = await client.GetAsync(url);
        return (int)result.StatusCode;
    }

    public static async Task<int> Post(HttpClient client, string url, object input)
    {
        using var result = await client.PostAsJsonAsync(url, input);
        return (int)result.StatusCode;
    }
}
