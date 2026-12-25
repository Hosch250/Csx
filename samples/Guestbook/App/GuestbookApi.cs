using System.Net;
using System.Net.Http.Json;
using GuestbookShared;

namespace GuestbookSample;

/// <summary>The requests to the server.</summary>
public static class GuestbookApi
{
    private static readonly HttpClient Client = new() { BaseAddress = new(Window.Location.Origin) };

    public static async Task<Message[]> LoadAsync(CancellationToken cancel) =>
        await Client.GetFromJsonAsync("/api/messages", GuestbookJson.Default.MessageArray, cancel) ?? [];

    /// <summary>Returns the message as the server stored it, or why it didn't.</summary>
    public static async Task<(Message? Added, string? Problem)> SendAsync(NewMessage message)
    {
        try
        {
            using var response = await Client.PostAsJsonAsync("/api/messages", message, GuestbookJson.Default.NewMessage);
            if (response.StatusCode == HttpStatusCode.BadRequest)
                return (null, (await response.Content.ReadFromJsonAsync(GuestbookJson.Default.Rejection))?.Reason);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync(GuestbookJson.Default.Message), null);
        }
        catch (HttpRequestException)
        {
            return (null, "The server didn't answer. Try again.");
        }
    }
}
