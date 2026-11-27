using JoyReactor.Accordion.Logic.Media;
using JoyReactor.Accordion.Logic.Onnx;
using JoyReactor.Accordion.Logic.SearchMedia;
using JoyReactor.Accordion.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using Qdrant.Client;
using Qdrant.Client.Grpc;
using System.Net.Mime;

namespace JoyReactor.Accordion.Tests;

[TestClass]
public sealed class SearchMediaServiceTests
{
    protected const int Limit = 3;
    protected const float ScoreThreshold = 0.9f;

    protected IHost Host { get; set; }
    protected TestDependencyProvider DependencyProvider { get; set; }

    [TestInitialize]
    public void TestInitialize()
    {
        var mediaReducer = new Mock<IMediaReducer>();
        var onnxVectorConverter = new Mock<IOnnxVectorConverter>();
        var qdrantClient = new Mock<IQdrantClient>();
        qdrantClient.SetReturnsDefault(Task.FromResult<IReadOnlyList<ScoredPoint>>([]));

        var builder = TestHostApplicationBuilder.CreateInMemory();
        builder.Services.AddSingleton(mediaReducer.Object);
        builder.Services.AddSingleton(onnxVectorConverter.Object);
        builder.Services.AddSingleton(qdrantClient.Object);

        Host = builder.Build();
        DependencyProvider = new TestDependencyProvider(Host.Services);
    }

    [TestCleanup]
    public void TestCleanup()
    {
        Host.Dispose();
    }

    [TestMethod]
    [DataRow("https://www.google.com/images/branding/googlelogo/2x/googlelogo_color_272x92dp.png")]
    [DataRow("https://img2.joyreactor.cc/pics/post/the-dark-harmony-wallpaper-foto-4.jpeg")]
    [DataRow("https://img10.joyreactor.cc/pics/post/Anime-%D1%84%D1%8D%D0%BD%D0%B4%D0%BE%D0%BC%D1%8B-Bocchi-the-Rock!-7795088.jpeg")]    
    public async Task DownloadAndSearchAsync_Downloads(string url)
    {
        var result = await DependencyProvider.SearchMediaService.DownloadAndSearchAsync(new Uri(url), Limit, ScoreThreshold, default);

        Assert.IsTrue(result.IsSuccess, string.Join("; ", result.Errors.Select(e => e.Message)));
    }

    [TestMethod]
    [DataRow("https://www.google.com/this-file-does-not-exist.png")]
    [DataRow("https://google.com/")]
    [DataRow("https://localhost/image.png")]
    [DataRow("https://localtest.me/image.png")]
    [DataRow("https://joyreactor.cc/post/22")]
    public async Task DownloadAndSearchAsync_Fails(string url)
    {
        var result = await DependencyProvider.SearchMediaService.DownloadAndSearchAsync(new Uri(url), Limit, ScoreThreshold, default);

        Assert.IsTrue(result.IsFailed);
    }

    [TestMethod]
    [DataRow("picture")]
    [DataRow("picture.exe")]
    [DataRow("picture.jpg.html")]
    public async Task UploadAndSearchAsync_NotAllowedExtension_Fails(string fileName)
    {
        using var stream = new MemoryStream([1, 2, 3]);

        var result = await DependencyProvider.SearchMediaService.UploadAndSearchAsync(MediaTypeNames.Image.Jpeg, fileName, stream, Limit, ScoreThreshold, default);

        Assert.IsTrue(result.IsFailed);
    }

    [TestMethod]
    public async Task UploadAndSearchAsync_TooLarge_Fails()
    {
        var fileName = "picture.jpg";
        using var stream = new MemoryStream(new byte[SearchMediaService.FileSizeLimit + 1]);

        var result = await DependencyProvider.SearchMediaService.UploadAndSearchAsync(MediaTypeNames.Image.Jpeg, fileName, stream, Limit, ScoreThreshold, default);

        Assert.IsTrue(result.IsFailed);
    }
}