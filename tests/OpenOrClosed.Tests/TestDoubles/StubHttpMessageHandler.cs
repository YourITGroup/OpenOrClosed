using System.Net;
using System.Text;

namespace OpenOrClosed.Tests.TestDoubles;

/// <summary>
/// Serves canned responses by path (such as <c>rules/AU.json</c>) and records each request's path.
/// A path with no response gives 404. Set <see cref="Throw"/> to fail every request.
/// </summary>
public sealed class StubHttpMessageHandler : HttpMessageHandler
{
    public Dictionary<string, (HttpStatusCode Status, string Body)> Responses { get; } = new(StringComparer.Ordinal);

    public List<string> Requests { get; } = [];

    public Exception? Throw { get; set; }

    public void Serve(string path, string body) => Responses[path] = (HttpStatusCode.OK, body);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath.TrimStart('/');
        lock (Requests)
        {
            Requests.Add(path);
        }

        if (Throw is not null)
        {
            throw Throw;
        }

        var (status, body) = Responses.TryGetValue(path, out var response) ? response : (HttpStatusCode.NotFound, string.Empty);
        return Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
            RequestMessage = request,
        });
    }
}

/// <summary>Hands out clients over one shared handler, which it never disposes.</summary>
public sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public List<string> Names { get; } = [];

    public HttpClient CreateClient(string name)
    {
        Names.Add(name);
        return new HttpClient(handler, disposeHandler: false);
    }
}
