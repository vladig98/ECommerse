using Serilog;

namespace ECommerce.Catalog.Extensions;

public static class WebBuilderExtensions
{
    extension(WebApplicationBuilder builder)
    {
        public WebApplicationBuilder AddDatabase()
        {
            string connectionString = builder.Configuration.GetConnectionString("Main")
                ?? throw new InvalidOperationException("Missing connection string.");

            builder.Services.AddSingleton<AuditInterceptor>();
            builder.Services.AddSingleton<OutboxInterceptor>();

            builder.Services.AddDbContext<MainDbContext>((serviceProvider, options) =>
            {
                AuditInterceptor auditInterceptor = serviceProvider.GetRequiredService<AuditInterceptor>();
                OutboxInterceptor outboxInterceptor = serviceProvider.GetRequiredService<OutboxInterceptor>();

                options.UseNpgsql(connectionString)
                   .AddInterceptors(auditInterceptor, outboxInterceptor);
            });

            return builder;
        }

        public WebApplicationBuilder AddOpenTelemetry()
        {
            builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService("CatalogService"))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation()
                .AddNpgsql()
                .AddSource("ECommerce.Catalog.Kafka")
                .AddConsoleExporter()
                .AddOtlpExporter())
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddConsoleExporter()
                .AddOtlpExporter());

            return builder;
        }

        public WebApplicationBuilder AddKafkaAvroSchema()
        {
            KafkaSettings kafkaSettings = builder.Configuration
                .GetSection("KafkaSettings")
                .Get<KafkaSettings>()
                ?? throw new InvalidOperationException("The KafkaSettings section is missing.");

            string bootstrapServers = string.IsNullOrWhiteSpace(kafkaSettings.Server) ? "localhost:9092" : kafkaSettings.Server;
            string schemaRegistryUrl = string.IsNullOrWhiteSpace(kafkaSettings.SchemaRegistryUrl) ? "http://localhost:8081" : kafkaSettings.SchemaRegistryUrl;

            // One producer is shared by the whole app, because it's thread-safe and each one opens its own connections
            builder.Services.AddSingleton(sp =>
            {
                ISchemaRegistryClient schemaRegistry = sp.GetRequiredService<ISchemaRegistryClient>();
                ProducerConfig config = new() { BootstrapServers = bootstrapServers };

                if (!string.IsNullOrWhiteSpace(kafkaSettings.Username))
                {
                    config.SecurityProtocol = SecurityProtocol.SaslSsl;
                    config.SaslMechanism = SaslMechanism.Plain;
                    config.SaslUsername = kafkaSettings.Username;
                    config.SaslPassword = kafkaSettings.Password;
                }

                AvroSerializerConfig avroSerializerConfig = new()
                {
                    SubjectNameStrategy = SubjectNameStrategy.Record
                };

                return new ProducerBuilder<string, ISpecificRecord>(config)
                    .SetValueSerializer(new AvroSerializer<ISpecificRecord>(schemaRegistry, avroSerializerConfig))
                    .Build();
            });

            // Each background service needs its own consumer, because a consumer has one subscription and one reader
            builder.Services.AddTransient(sp =>
            {
                ISchemaRegistryClient schemaRegistry = sp.GetRequiredService<ISchemaRegistryClient>();
                ConsumerConfig config = new()
                {
                    BootstrapServers = bootstrapServers,
                    GroupId = "catalog-service-group",
                    AutoOffsetReset = AutoOffsetReset.Earliest,
                    EnableAutoCommit = false
                };

                if (!string.IsNullOrWhiteSpace(kafkaSettings.Username))
                {
                    config.SecurityProtocol = SecurityProtocol.SaslSsl;
                    config.SaslMechanism = SaslMechanism.Plain;
                    config.SaslUsername = kafkaSettings.Username;
                    config.SaslPassword = kafkaSettings.Password;
                }

                return new ConsumerBuilder<string, ISpecificRecord>(config)
                    .SetValueDeserializer(new AvroDeserializer<ISpecificRecord>(schemaRegistry).AsSyncOverAsync())
                    .Build();
            });

            builder.Services.AddSingleton<ISchemaRegistryClient>(sp =>
            {
                SchemaRegistryConfig config = new() { Url = schemaRegistryUrl };

                if (!string.IsNullOrWhiteSpace(kafkaSettings.Username))
                {
                    config.BasicAuthUserInfo = $"{kafkaSettings.Username}:{kafkaSettings.Password}";
                }

                return new CachedSchemaRegistryClient(config);
            });

            return builder;
        }

        public WebApplicationBuilder AddCache()
        {
            string connectionString = builder.Configuration.GetConnectionString("Redis")
                ?? throw new InvalidOperationException("Missing Redis connection string.");

            builder.Services.AddHybridCache();

            // An empty value means no Redis, for example on a developer's machine. HybridCache then only uses the memory of the app
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return builder;
            }

            // By default, every request waits 5 seconds or more for Redis when it is down, before it reads from the database
            ConfigurationOptions redisOptions = ConfigurationOptions.Parse(connectionString);
            redisOptions.AbortOnConnectFail = false; // Keep reconnecting in the background
            redisOptions.BacklogPolicy = BacklogPolicy.FailFast;
            redisOptions.ConnectTimeout = 500;

            builder.Services.AddStackExchangeRedisCache(options => options.ConfigurationOptions = redisOptions);

            return builder;
        }

        public WebApplicationBuilder MapSettings()
        {
            builder.Services.Configure<KafkaSettings>(builder.Configuration.GetSection("KafkaSettings"));
            return builder;
        }

        public WebApplicationBuilder ConfigureRouting()
        {
            builder.Services.AddOpenApi();

            builder.Services.Configure<RouteOptions>(options =>
            {
                options.LowercaseUrls = true;
                options.LowercaseQueryStrings = true;
            });

            return builder;
        }

        public WebApplicationBuilder ConfigureSerilog()
        {
            builder.Services.AddSerilog();

            return builder;
        }

        public WebApplicationBuilder ConfigureAuth()
        {
            builder.Services.AddAuthentication();
            builder.Services.AddAuthorization();

            return builder;
        }

        public WebApplicationBuilder RegisterApplicationServices()
        {
            // Messaging Abstractions
            builder.Services.AddSingleton<IMessageProducer, KafkaMessageProducer>();
            builder.Services.AddTransient<IMessageConsumer, KafkaMessageConsumer>();

            // Repositories
            builder.Services.AddScoped<IProductsRepository, ProductsRepository>();
            builder.Services.AddScoped<ICategoryRepository, CategoryRepository>();
            builder.Services.AddScoped<IVariantAttributeRepository, VariantAttributeRepository>();

            // Services
            builder.Services.AddScoped<IPageChecker, PageChecker>();
            builder.Services.AddKeyedScoped<IProductService, ProductService>(KeyedServices.ProductService);
            builder.Services.AddKeyedScoped<IProductService, CachedProductService>(KeyedServices.CachedProductService);

            builder.Services.AddKeyedScoped<ICategoryService, CategoryService>(KeyedServices.CategoryService);
            builder.Services.AddKeyedScoped<ICategoryService, CachedCategoryService>(KeyedServices.CachedCategoryService);

            builder.Services.AddKeyedScoped<IVariantAttributeService, VariantAttributeService>(KeyedServices.AttributeService);
            builder.Services.AddKeyedScoped<IVariantAttributeService, CachedVariantAttributeService>(KeyedServices.CachedAttributeService);

            // Background Services
            builder.Services.AddHostedService<OutboxPublisherService>();
            builder.Services.AddHostedService<InventoryConsumerService>();

            // System Helpers
            builder.Services.AddSingleton(TimeProvider.System);
            builder.Services.AddSingleton<IGuidGenerator, GuidGenerator>();

            // Validation
            builder.Services.AddValidation();

            // Reject requests with missing fields instead of silently using default values
            builder.Services.ConfigureHttpJsonOptions(options =>
            {
                options.SerializerOptions.RespectRequiredConstructorParameters = true;
                options.SerializerOptions.RespectNullableAnnotations = true;
            });

            return builder;
        }
    }
}
