using JoyReactor.Accordion.Logic.ApiClient;
using JoyReactor.Accordion.Logic.BandCamp;
using JoyReactor.Accordion.Logic.Crawlers;
using JoyReactor.Accordion.Logic.Media;
using JoyReactor.Accordion.Logic.Onnx;
using JoyReactor.Accordion.Logic.Parsers;
using JoyReactor.Accordion.Logic.SoundCloud;
using JoyReactor.Accordion.WebAPI.Auth;
using JoyReactor.Accordion.WebAPI.BackgroudServices.CatchUps;
using JoyReactor.Accordion.WebAPI.BackgroudServices.Cron;
using JoyReactor.Accordion.WebAPI.BackgroudServices.Publishers;
using JoyReactor.Accordion.WebAPI.BackgroudServices.Temp;
using JoyReactor.Accordion.WebAPI.Controllers;
using JoyReactor.Accordion.WebAPI.Extensions;
using JoyReactor.Accordion.WebAPI.Models;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;
using Serilog;
using System.Collections.Frozen;
using System.Reflection;
using System.Text;
using Telegram.Bot;

Console.OutputEncoding = Encoding.UTF8;

var builder = WebApplication.CreateBuilder(args);
builder.AddLogging();
builder.AddOptionsFromConfiguration();
builder.AddDatabases();
builder.AddMessageQueue();
builder.AddInferenceSession();
builder.AddRateLimiter();
builder.AddHealthChecks();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    options.ForwardLimit = 5;
});

var userAgent = $"JoyReactor.Accordion/{Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3)} (Bot; +https://github.com/ivaxor/joyreactor-accordion)";

builder.Services.AddHttpClient();
builder.Services
    .AddHttpClient<IMediaDownloader, MediaDownloader>(httpClient =>
    {
        httpClient.DefaultRequestHeaders.Add("Referer", "https://joyreactor.cc/");
        httpClient.DefaultRequestHeaders.Add("User-Agent", userAgent);
    });
builder.Services
    .AddHttpClient<SearchMediaController>(httpClient =>
    {
        httpClient.DefaultRequestHeaders.Add("User-Agent", userAgent);
    });
builder.Services
    .AddHttpClient<IBandCampApiClient, BandCampApiClient>(httpClient =>
    {
        httpClient.DefaultRequestHeaders.Add("User-Agent", userAgent);
        httpClient.Timeout = TimeSpan.FromSeconds(10);
        httpClient.MaxResponseContentBufferSize = 2 * 1024 * 1024;
    })
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
    });
builder.Services
    .AddHttpClient<ISoundCloudApiClient, SoundCloudApiClient>(httpClient =>
    {
        httpClient.DefaultRequestHeaders.Add("User-Agent", userAgent);
    });

builder.Services
    .AddHttpClient(nameof(TelegramBotClient))
    .AddTypedClient<ITelegramBotClient>((httpClient, serviceProvider) =>
    {
        var settings = serviceProvider.GetRequiredService<IOptions<TelegramBotSettings>>();
        return new TelegramBotClient(settings.Value.Token, httpClient);
    });

builder.Services.AddSingleton<IApiClientProvider, ApiClientProvider>();
builder.Services.AddSingleton<ITagClient, TagClient>();
builder.Services.AddScoped<ITagCrawler, TagCrawler>();
builder.Services.AddSingleton<IPostClient, PostClient>();
builder.Services.AddScoped<IPostParser, PostParser>();
builder.Services.AddSingleton<IMediaReducer, MediaReducer>();
builder.Services.AddSingleton<IOnnxVectorConverter, OnnxVectorConverter>();
builder.Services.AddSingleton<IChangedPostClient, ChangedPostClient>();
builder.Services.AddSingleton<ISoundCloudApiClient, SoundCloudApiClient>();

builder.Services.AddHostedService<PostPictureCreatedCatchUp>();
builder.Services.AddHostedService<VectorCreatedCatchUp>();

builder.Services.AddHostedService<SqlVectorCleaner>();
builder.Services.AddHostedService<TelegramBotReceiver>();

builder.Services.AddHostedService<ChangedApiPostPublisher>();
builder.Services.AddHostedService<CrawlerApiPostPublisher>();

builder.Services.AddHostedService<EmptyPostEmbedsFixer>();
builder.Services.AddHostedService<RootTagsCrawler>();
builder.Services.AddHostedService<TagSubTagsCrawler>();

builder.Services.AddMemoryCache();
builder.Services.AddAuthentication()
    .AddScheme<ApiKeyAuthenticationSchemeOptions, ApiKeyAuthenticationSchemeHandler>("ApiKeyAuthenticationScheme", options =>
    {
        var authSettings = builder.Configuration.GetSection(nameof(AuthSettings)).Get<AuthSettings>();
        options.ApiKeys = authSettings.ApiKeys.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    });
builder.Services.AddAuthorization();
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddCors(options =>
{
    // TODO: Update with settings for prod
    options.AddDefaultPolicy(builder => builder
        .AllowAnyHeader()
        .AllowAnyOrigin()
        .AllowAnyMethod());
});

var app = builder.Build();
app.UseForwardedHeaders();
app.UseSerilogRequestLogging(options =>
{
    options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
    {
        if (httpContext.Request.Headers.TryGetValue("CF-Connecting-IP", out var cfConnectingIp))
            diagnosticContext.Set("CF-Connecting-IP", cfConnectingIp.FirstOrDefault());

        if (httpContext.Request.Headers.TryGetValue("CF-RAY", out var cfRay))
            diagnosticContext.Set("CF-Ray", cfRay.FirstOrDefault());

        if (httpContext.Request.Headers.TryGetValue("X-Forwarded-For", out var xForwardedFor))
            diagnosticContext.Set("X-Forwarded-For", xForwardedFor.FirstOrDefault());

        if (httpContext.Request.Headers.TryGetValue("Host", out var host))
            diagnosticContext.Set("Host", host.FirstOrDefault());

        if (httpContext.Request.Headers.TryGetValue("User-Agent", out var userAgent))
            diagnosticContext.Set("User-Agent", userAgent.FirstOrDefault());
    };
});
app.UseCors();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
    app.UseHttpsRedirection();
}
else
{
    //app.UseHttpsRedirection();
    //app.UseHsts();
    app.UseRateLimiter();
}

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/healthz");

app.Run();