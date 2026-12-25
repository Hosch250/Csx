using System.Net;
using System.Net.Http.Json;
using NotesShared;

namespace NotesTests;

/// <summary>Stands in for the server. The app's requests wait here until the test answers them, so a test can look at the page before and after.</summary>
internal sealed class FakeServer : HttpMessageHandler
{
    private readonly Queue<FakeRequest> _requests = [];

    public FakeServer() => Client = new(this) { BaseAddress = new("http://localhost/") };

    /// <summary>For the app.</summary>
    public HttpClient Client { get; }

    /// <summary>The oldest request that the test hasn't taken yet.</summary>
    public FakeRequest Take(string method)
    {
        Assert.True(_requests.TryDequeue(out var request), $"The app hasn't sent a {method} request.");
        Assert.Equal(method, request.Method);
        return request;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken cancel)
    {
        var request = new FakeRequest(message, cancel);
        _requests.Enqueue(request);
        return request.Response;
    }
}

internal sealed class FakeRequest(HttpRequestMessage message, CancellationToken cancel)
{
    private readonly TaskCompletionSource<HttpResponseMessage> _response = new();

    public string Method => message.Method.Method;
    public bool IsCanceled => cancel.IsCancellationRequested;
    internal Task<HttpResponseMessage> Response => _response.Task.WaitAsync(cancel);

    public Task<Note?> ReadNote() => message.Content!.ReadFromJsonAsync(NotesJson.Default.Note);

    public void Answer(params Note[] notes) => _response.SetResult(new(HttpStatusCode.OK) { Content = JsonContent.Create(notes) });
    public void Answer(HttpStatusCode status) => _response.SetResult(new(status));
}
