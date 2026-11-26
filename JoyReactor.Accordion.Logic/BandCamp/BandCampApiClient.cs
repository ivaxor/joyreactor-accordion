using JoyReactor.Accordion.Logic.BandCamp.Responses;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace JoyReactor.Accordion.Logic.BandCamp;

public partial class BandCampApiClient(HttpClient httpClient)
    : IBandCampApiClient
{
    [GeneratedRegex(@"<meta name=""bc-page-properties"" content=""([^""]+)"">")]
    private static partial Regex BcPagePropertiesRegex();

    public async Task<BandCampInfoResponse?> GetInfoAsync(string url, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !IsAllowedUri(uri))
            return null;

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return null;

        var html = await response.Content.ReadAsStringAsync(cancellationToken);

        var bcPagePropertiesMatch = BcPagePropertiesRegex().Match(html);
        if (!bcPagePropertiesMatch.Success)
            return null;

        var bcPagePropertiesJson = WebUtility.HtmlDecode(bcPagePropertiesMatch.Groups[1].Value);
        return JsonSerializer.Deserialize<BandCampInfoResponse>(bcPagePropertiesJson) ?? throw new NullReferenceException();
    }

    private static bool IsAllowedUri(Uri uri)
    {
        const string BandCampHost = "bandcamp.com";

        if (uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo))
            return false;

        var host = uri.IdnHost;
        return host.Equals(BandCampHost, StringComparison.OrdinalIgnoreCase)
            || host.EndsWith($".{BandCampHost}", StringComparison.OrdinalIgnoreCase);
    }
}

public interface IBandCampApiClient
{
    Task<BandCampInfoResponse?> GetInfoAsync(string url, CancellationToken cancellationToken);
}