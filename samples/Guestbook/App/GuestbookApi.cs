using System.Net;
using System.Net.Http.Json;
using System.Runtime.InteropServices.JavaScript;
using GuestbookShared;
using File = Csx.Browser.File;

namespace GuestbookSample;

/// <summary>The requests to the server.</summary>
public static class GuestbookApi
{
    private static readonly HttpClient Client = new() { BaseAddress = new(Window.Location.Origin) };

    public static async Task<Message[]> LoadAsync(CancellationToken cancel) =>
        await Client.GetFromJsonAsync("/api/messages", GuestbookJson.Default.MessageArray, cancel) ?? [];

    /// <summary>Returns the message as the server stored it, or why it didn't.</summary>
    public static async Task<(Message? Added, string? Problem)> SendAsync(string name, string text, File? photo)
    {
        // The server checks it too, but only after the whole upload.
        if (photo?.Size > Message.MaxPhotoSize) return (null, "The photo is larger than 2 MB.");

        using var content = new MultipartFormDataContent { { new StringContent(name), "name" }, { new StringContent(text), "text" } };
        try
        {
            if (photo is not null) content.Add(new ByteArrayContent(await photo.Bytes()), "photo", photo.Name);
            using var response = await Client.PostAsync("/api/messages", content);
            if (response.StatusCode == HttpStatusCode.BadRequest)
                return (null, (await response.Content.ReadFromJsonAsync(GuestbookJson.Default.Rejection))?.Reason);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync(GuestbookJson.Default.Message), null);
        }
        catch (JSException)
        {
            return (null, "The photo can't be read. Was it changed? Choose it again.");
        }
        catch (HttpRequestException)
        {
            return (null, "The server didn't answer. Try again.");
        }
    }
}
