using FluentResults;
using JoyReactor.Accordion.Logic.Database.Vector;
using JoyReactor.Accordion.Logic.Database.Vector.Entities;
using JoyReactor.Accordion.Logic.Database.Vector.Extensions;
using JoyReactor.Accordion.Logic.Media;
using JoyReactor.Accordion.Logic.Onnx;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Qdrant.Client;
using System.Collections.Frozen;
using System.Net.Mime;

namespace JoyReactor.Accordion.Logic.SearchMedia;

public class SearchMediaService(
    HttpClient httpClient,
    IMediaReducer mediaReducer,
    IOnnxVectorConverter onnxVectorConverter,
    IQdrantClient qdrantClient,
    IOptions<QdrantSettings> qdrantSettings,
    ILogger<SearchMediaService> logger)
    : ISearchMediaService
{
    public const int FileSizeLimit = 100 * 1024 * 1024;
    protected const int MemoryBufferThreshold = 1024 * 1024;

    protected static readonly FrozenSet<string> AllowedMimeTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        MediaTypeNames.Image.Png,
        MediaTypeNames.Image.Jpeg,
        MediaTypeNames.Image.Gif,
        MediaTypeNames.Image.Bmp,
        MediaTypeNames.Image.Tiff,
        "video/mp4",
        "video/webm",
        MediaTypeNames.Image.Webp,
    }.ToFrozenSet();

    protected static readonly FrozenSet<string> AllowedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "png",
        "jpeg",
        "jpg",
        "gif",
        "bmp",
        "tiff",
        "mp4",
        "webm",
        "webp",
    }.ToFrozenSet();

    protected static readonly FrozenSet<string> JoyReactorDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "reactor.cc",
        "joyreactor.cc",
        "joyreactor.com",
    }.ToFrozenSet();

    public async Task<Result<PictureScoredPoint[]>> DownloadAndSearchAsync(
        Uri uri,
        int limit,
        float threshold,
        CancellationToken cancellationToken)
    {
        using var downloadRequest = new HttpRequestMessage(HttpMethod.Get, uri);

        var referer = JoyReactorDomains.FirstOrDefault(domain => IsSameOrSubdomain(uri, domain));
        if (referer != null)
            downloadRequest.Headers.Add("Referer", $"https://{referer}");

        try
        {
            using var downloadResponse = await httpClient.SendAsync(downloadRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!downloadResponse.IsSuccessStatusCode)
                return Result.Fail(new Error($"Failed to download file using provided url"));

            if (downloadResponse.Content.Headers.ContentLength >= FileSizeLimit)
                return Result.Fail(new Error($"Media size is too big. Max size is {FileSizeLimit} bytes"));

            var mediaType = downloadResponse.Content.Headers.ContentType?.MediaType;
            if (mediaType == null || !AllowedMimeTypes.Contains(mediaType))
                return Result.Fail(new Error("Media type is not allowed"));

            await using var stream = await downloadResponse.Content.ReadAsStreamAsync(cancellationToken);
            return await SearchAsync(mediaType, stream, limit, threshold, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            return Result.Fail(new Error("Failed to download file using provided url").CausedBy(exception));
        }
    }

    public async Task<Result<PictureScoredPoint[]>> UploadAndSearchAsync(
        string contentType,
        string fileName,
        Stream stream,
        int limit,
        float threshold,
        CancellationToken cancellationToken)
    {
        if (!AllowedMimeTypes.Contains(contentType))
            return Result.Fail(new Error("Media type is not allowed"));

        var mediaExtension = Path.GetExtension(fileName).TrimStart('.');
        if (!AllowedExtensions.Contains(mediaExtension))
            return Result.Fail(new Error("Media extension type is not allowed"));

        return await SearchAsync(contentType, stream, limit, threshold, cancellationToken);
    }

    protected async Task<Result<PictureScoredPoint[]>> SearchAsync(
        string mimeType,
        Stream stream,
        int limit,
        float threshold,
        CancellationToken cancellationToken)
    {
        await using var bufferedStream = new FileBufferingReadStream(stream, MemoryBufferThreshold, FileSizeLimit, Path.GetTempPath);
        try
        {
            await bufferedStream.DrainAsync(cancellationToken);
        }
        catch (IOException exception) when (exception.Message.Contains("limit exceeded", StringComparison.OrdinalIgnoreCase))
        {
            return Result.Fail(new Error("Media size is too big").CausedBy(exception));
        }
        bufferedStream.Position = 0;

        using var processedImage = await mediaReducer.ReduceAsync(mimeType, bufferedStream, cancellationToken);
        var vector = await onnxVectorConverter.ConvertAsync(processedImage);
        var results = await qdrantClient.SearchAsync(qdrantSettings.Value.CollectionName, limit, threshold, vector, cancellationToken);

        var groupedResults = results.GroupBy(g => g.PostAttributeId).ToArray();
        foreach (var groupedResult in groupedResults.Where(g => g.Count() > 1))
        {
            var postIds = groupedResult.Select(r => r.PostId);
            var postAttributeIds = groupedResult.Select(r => r.PostAttributeId);

            logger.LogWarning("Duplicates found in result search. PostIds: {PostIds}. PostAttributeIds: {PostAttributeId}.", postIds, postAttributeIds);
        }

        return groupedResults.Select(g => g.First()).ToArray();
    }

    protected static bool IsSameOrSubdomain(Uri uri, string domain)
    {
        return uri.IdnHost.Equals(domain, StringComparison.OrdinalIgnoreCase)
            || uri.IdnHost.EndsWith($".{domain}", StringComparison.OrdinalIgnoreCase);
    }
}

public interface ISearchMediaService
{
    Task<Result<PictureScoredPoint[]>> DownloadAndSearchAsync(Uri uri, int limit, float threshold, CancellationToken cancellationToken);
    Task<Result<PictureScoredPoint[]>> UploadAndSearchAsync(string contentType, string fileName, Stream stream, int limit, float threshold, CancellationToken cancellationToken);
}