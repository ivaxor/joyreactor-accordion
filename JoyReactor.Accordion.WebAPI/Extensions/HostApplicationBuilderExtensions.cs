using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Serilog.Sinks;
using JoyReactor.Accordion.Logic.ApiClient;
using JoyReactor.Accordion.Logic.BandCamp;
using JoyReactor.Accordion.Logic.Database.Sql;
using JoyReactor.Accordion.Logic.Database.Vector;
using JoyReactor.Accordion.Logic.Media;
using JoyReactor.Accordion.Logic.Onnx;
using JoyReactor.Accordion.Logic.SearchMedia;
using JoyReactor.Accordion.Logic.SoundCloud;
using JoyReactor.Accordion.WebAPI.Auth;
using JoyReactor.Accordion.WebAPI.Consumers;
using JoyReactor.Accordion.WebAPI.HealthChecks;
using JoyReactor.Accordion.WebAPI.Http;
using JoyReactor.Accordion.WebAPI.Models;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.ML.OnnxRuntime;
using Qdrant.Client;
using Qdrant.Client.Grpc;
using RabbitMQ.Client;
using Serilog;
using System.Reflection;
using System.Threading.RateLimiting;

namespace JoyReactor.Accordion.WebAPI.Extensions;

public static class HostApplicationBuilderExtensions
{
    public static void AddLogging(this WebApplicationBuilder builder)
    {
        builder.Host.UseSerilog((context, services, configuration) =>
        {
            configuration
                .ReadFrom.Configuration(context.Configuration)
                .Enrich.FromLogContext()
                .Enrich.WithMachineName()
                .WriteTo.Console();

            var elasticsearchUri = context.Configuration["Serilog:ElasticsearchUri"];
            if (!string.IsNullOrWhiteSpace(elasticsearchUri))
            {
                configuration.WriteTo.Elasticsearch([new Uri(elasticsearchUri)], options =>
                {
                    options.DataStream = new DataStreamName("logs", context.HostingEnvironment.ApplicationName.ToLower(), context.HostingEnvironment.EnvironmentName.ToLower());
                    options.BootstrapMethod = BootstrapMethod.Failure;
                });
            }

            if (context.HostingEnvironment.IsDevelopment())
                configuration.WriteTo.Debug();
        });
    }

    public static void AddHttpClient(this IHostApplicationBuilder builder)
    {
        var userAgent = $"JoyReactor.Accordion/{Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3)} (Bot; +https://github.com/ivaxor/joyreactor-accordion)";

        builder.Services.AddHttpClient();

        builder.Services
            .AddHttpClient<IMediaDownloader, MediaDownloader>(httpClient =>
            {
                httpClient.DefaultRequestHeaders.Add("Referer", "https://joyreactor.cc/");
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
            .AddHttpClient<ISearchMediaService, SearchMediaService>(httpClient =>
            {
                httpClient.DefaultRequestHeaders.Add("User-Agent", userAgent);
                httpClient.Timeout = TimeSpan.FromSeconds(30);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false,
                ConnectCallback = PublicNetworkConnectCallback.ConnectAsync,
            });
    }

    public static void AddOptionsFromConfiguration(this IHostApplicationBuilder builder)
    {
        builder.Services.Configure<AuthSettings>(builder.Configuration.GetSection(nameof(AuthSettings)));
        builder.Services.Configure<ApiClientSettings>(builder.Configuration.GetSection(nameof(ApiClientSettings)));
        builder.Services.Configure<MediaSettings>(builder.Configuration.GetSection(nameof(MediaSettings)));
        builder.Services.Configure<OnnxSettings>(builder.Configuration.GetSection(nameof(OnnxSettings)));
        builder.Services.Configure<PostgreSqlSettings>(builder.Configuration.GetSection(nameof(PostgreSqlSettings)));
        builder.Services.Configure<QdrantSettings>(builder.Configuration.GetSection(nameof(QdrantSettings)));
        builder.Services.Configure<RabbitMqSettings>(builder.Configuration.GetSection(nameof(RabbitMqSettings)));
        builder.Services.Configure<BackgroundServiceSettings>(builder.Configuration.GetSection(nameof(BackgroundServiceSettings)));
        builder.Services.Configure<ConsumersSettings>(builder.Configuration.GetSection(nameof(ConsumersSettings)));
        builder.Services.Configure<RateLimiterSettings>(builder.Configuration.GetSection(nameof(RateLimiterSettings)));
        builder.Services.Configure<TelegramBotSettings>(builder.Configuration.GetSection(nameof(TelegramBotSettings)));
    }

    public static void AddDatabases(this IHostApplicationBuilder builder)
    {
        builder.Services.AddDbContext<SqlDatabaseContext>((serviceProvider, options) =>
        {
            var settings = serviceProvider.GetRequiredService<IOptions<PostgreSqlSettings>>();
            options.UseNpgsql(settings.Value.ConnectionString, npgsqlOptions =>
            {
                npgsqlOptions.MigrationsAssembly(typeof(Program).Assembly.FullName);
            });

            if (builder.Environment.IsDevelopment())
            {
                options
                    .EnableDetailedErrors()
                    .EnableSensitiveDataLogging();
            }
        });

        builder.Services.AddSingleton<IQdrantClient, QdrantClient>(serviceProvider =>
        {
            var settings = serviceProvider.GetRequiredService<IOptions<QdrantSettings>>();
            var client = new QdrantClient(settings.Value.Host, settings.Value.Port);

            var isCollectionExists = client.CollectionExistsAsync(settings.Value.CollectionName).GetAwaiter().GetResult();
            if (!isCollectionExists)
            {
                client.CreateCollectionAsync(
                    collectionName: settings.Value.CollectionName,
                    vectorsConfig: new VectorParams
                    {
                        Size = settings.Value.CollectionVectorSize,
                        Distance = Distance.Cosine,
                        Datatype = Datatype.Float32,
                        OnDisk = true,
                    },
                    onDiskPayload: true,
                    quantizationConfig: new QuantizationConfig
                    {
                        Scalar = new ScalarQuantization
                        {
                            Type = QuantizationType.Int8,
                            AlwaysRam = false,
                        },
                    },
                    hnswConfig: new HnswConfigDiff()
                    {
                        OnDisk = false,
                    }).GetAwaiter().GetResult();
            }

            var collectionInfo = client.GetCollectionInfoAsync(settings.Value.CollectionName).GetAwaiter().GetResult();

            if (!collectionInfo.PayloadSchema.ContainsKey("contentVersion"))
                client.CreatePayloadIndexAsync(collectionName: settings.Value.CollectionName, fieldName: "contentVersion", schemaType: PayloadSchemaType.Integer).GetAwaiter().GetResult();

            if (!collectionInfo.PayloadSchema.ContainsKey("postId"))
                client.CreatePayloadIndexAsync(collectionName: settings.Value.CollectionName, fieldName: "postId", schemaType: PayloadSchemaType.Integer).GetAwaiter().GetResult();

            if (!collectionInfo.PayloadSchema.ContainsKey("postAttributeId"))
                client.CreatePayloadIndexAsync(collectionName: settings.Value.CollectionName, fieldName: "postAttributeId", schemaType: PayloadSchemaType.Integer).GetAwaiter().GetResult();

            if (!collectionInfo.PayloadSchema.ContainsKey("createdAt"))
                client.CreatePayloadIndexAsync(collectionName: settings.Value.CollectionName, fieldName: "createdAt", schemaType: PayloadSchemaType.Datetime).GetAwaiter().GetResult();

            return client;
        });
    }

    public static void AddMessageQueue(this IHostApplicationBuilder builder)
    {
        builder.Services.AddMassTransit(busConfigurator =>
        {
            busConfigurator.UsingRabbitMq((context, rabbitConfigurator) =>
            {
                var rabbitMqSetting = builder.Configuration.GetSection(nameof(RabbitMqSettings)).Get<RabbitMqSettings>();

                rabbitConfigurator.Host(rabbitMqSetting.Host, rabbitMqSetting.VirtualHost, rabbitHostConfigurator =>
                {
                    rabbitHostConfigurator.Username(rabbitMqSetting.UserName);
                    rabbitHostConfigurator.Password(rabbitMqSetting.Password);
                });

                rabbitConfigurator.ConfigureEndpoints(context);
            });

            var consumersSettings = builder.Configuration.GetSection(nameof(ConsumersSettings)).Get<ConsumersSettings>();

            if (consumersSettings.ConsumersEnabled[nameof(ApiPostCreatedConsumer)]) busConfigurator.AddConsumer<ApiPostCreatedConsumer, ApiPostCreatedConsumerDefinition>();
            if (consumersSettings.ConsumersEnabled[nameof(PostPictureCreatedConsumer)]) busConfigurator.AddConsumer<PostPictureCreatedConsumer, PostPictureCreatedConsumerDefinition>();
            if (consumersSettings.ConsumersEnabled[nameof(VectorCreatedConsumer)]) busConfigurator.AddConsumer<VectorCreatedConsumer, VectorCreatedConsumerDefinition>();
            if (consumersSettings.ConsumersEnabled[nameof(VoteCreatedConsumer)]) busConfigurator.AddConsumer<VoteCreatedConsumer, VoteCreatedConsumerDefinition>();
        });
    }

    public static void AddInferenceSession(this IHostApplicationBuilder builder)
    {
        builder.Services.AddSingleton(serviceProvider =>
        {
            var settings = serviceProvider.GetRequiredService<IOptions<OnnxSettings>>();

            var options = new Microsoft.ML.OnnxRuntime.SessionOptions();
            if (settings.Value.UseCpu)
                options.AppendExecutionProvider_CPU();
            if (settings.Value.UseCuda)
                options.AppendExecutionProvider_CUDA(int.Parse(settings.Value.DeviceId));
            if (settings.Value.UseRocm)
                options.AppendExecutionProvider_ROCm(int.Parse(settings.Value.DeviceId));
            if (settings.Value.UseOpenVino)
                options.AppendExecutionProvider_OpenVINO(settings.Value.DeviceId);

            return new InferenceSession(settings.Value.ModelPath, options);
        });
    }

    public static void AddRateLimiter(this IHostApplicationBuilder builder)
    {
        if (builder.Environment.IsDevelopment())
            return;

        builder.Services.AddRateLimiter(options =>
        {
            var settings = builder.Configuration
                .GetSection(nameof(RateLimiterSettings))
                .Get<RateLimiterSettings>();

            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
            {
                var realIp = httpContext.Request.Headers["X-Real-Ip"].FirstOrDefault();
                var forwardedFor = httpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault();
                var remoteIp = httpContext.Connection.RemoteIpAddress?.ToString();

                var partitionKey = realIp ?? forwardedFor ?? remoteIp ?? "unknown";

                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        AutoReplenishment = true,
                        PermitLimit = settings.PermitLimit,
                        QueueLimit = 0,
                        Window = settings.Window,
                    });
            });
        });
    }

    public static void AddHealthChecks(this IHostApplicationBuilder builder)
    {
        builder.Services
            .AddHealthChecks()
            .AddDbContextCheck<SqlDatabaseContext>("SqlDatabase")
            .AddCheck<VectorDatabaseContextHealthCheck>("VectorDatabase")
            .AddRabbitMQ(async (serviceProvider) =>
            {
                var rabbitMqSetting = serviceProvider.GetRequiredService<IOptions<RabbitMqSettings>>();
                var factory = new ConnectionFactory
                {
                    HostName = rabbitMqSetting.Value.Host,
                    UserName = rabbitMqSetting.Value.UserName,
                    Password = rabbitMqSetting.Value.Password,
                    VirtualHost = rabbitMqSetting.Value.VirtualHost,
                };
                return await factory.CreateConnectionAsync();
            },
            "MQ");
    }
}