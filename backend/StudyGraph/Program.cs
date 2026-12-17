using StudyGraph.Infrastructure.Messaging;
using StudyGraph.Infrastructure.MongoDB;
using MongoDB.Driver;
using System.Text.Json.Serialization;
using StudyGraph.Application.Validators;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using Microsoft.EntityFrameworkCore;
using StudyGraph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Minio;
using StudyGraph.API.Endpoints;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Application.Services.Implementations;
using StudyGraph.Domain.Entities;
using StudyGraph.Infrastructure.Persistence.Repositories.Implementations;
using StudyGraph.Application.Graph.Repositories.Interfaces;
using StudyGraph.Application.Graph.Services.Interfaces;
using StudyGraph.Application.Graph.Services.Implementations;
using StudyGraph.Infrastructure.Storage;
using StudyGraph.Infrastructure.Notifications;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddHttpClient("Ollama", client => client.Timeout = TimeSpan.FromMinutes(3));
builder.Services.AddOpenApi();

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        policy.WithOrigins(builder.Configuration["Frontend:Origin"] ?? "http://localhost:5173")
            .AllowCredentials()
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("DefaultConnection"));
});


builder.Services.AddScoped<IUserRepository, UserRepository>();

builder.Services.AddScoped<IAuthService, AuthService>();

builder.Services.AddScoped<
    IPasswordHasher<User>,
    PasswordHasher<User>>();


builder.Services.AddScoped<
    IJwtTokenService, JwtTokenService>();

var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException(
        "JWT key is missing.");

if (Encoding.UTF8.GetByteCount(jwtKey) < 32)
    throw new InvalidOperationException(
        "JWT key must contain at least 32 bytes.");

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException(
        "JWT issuer is missing.");

var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException(
        "JWT audience is missing.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;

        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtIssuer,

                ValidateAudience = true,
                ValidAudience = jwtAudience,

                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,

                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(jwtKey)),

                RoleClaimType =
                    System.Security.Claims.ClaimTypes.Role,

                ClockSkew = TimeSpan.Zero
            };
    });

builder.Services.AddAuthorization();

builder.Services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
builder.Services.AddScoped<IRefreshTokenService, RefreshTokenService>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("Auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});
builder.Services.Configure<FileUploadOptions>(builder.Configuration.GetSection("FileUpload"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<StudyTaskValidator>();
builder.Services.AddScoped<IStudyTaskRepository, StudyTaskRepository>();
builder.Services.AddScoped<IStudyTaskService, StudyTaskService>();
builder.Services.AddScoped<IProgressService, ProgressService>();
builder.Services.AddScoped<INotificationRepository, NotificationRepository>();
builder.Services.AddScoped<INotificationService, NotificationService>();
if (builder.Configuration.GetValue("Notifications:WorkerEnabled", true))
    builder.Services.AddHostedService<DeadlineReminderWorker>();

builder.Services.AddScoped<INoteRepository, NoteRepository>();
builder.Services.AddScoped<INoteService, NoteService>();
builder.Services.AddScoped<ICustomFieldRepository, CustomFieldRepository>();
builder.Services.AddScoped<ICustomFieldService, CustomFieldService>();
builder.Services.AddScoped<ITopicAccessRepository, TopicAccessRepository>();
builder.Services.AddScoped<ITopicAccessService, TopicAccessService>();
builder.Services.AddScoped<IGraphCatalogRepository, GraphCatalogRepository>();
builder.Services.AddScoped<IGraphTopicRepository, GraphTopicRepository>();
builder.Services.AddScoped<RoadmapCopyService>();
builder.Services.AddScoped<IRoadmapCopyRepository, RoadmapCopyRepository>();
builder.Services.AddScoped<IFileService, FileService>();
builder.Services.AddScoped<IFileRepository, FileRepository>();

builder.Services.AddScoped<IReportRepository, ReportRepository>();
builder.Services.AddScoped<IStatisticsService, StatisticsService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddSingleton<IPdfReportService, PdfReportService>();
var rabbitMq = builder.Configuration.GetSection("RabbitMq").Get<RabbitMqOptions>() ?? new();
var mongoDb = builder.Configuration.GetSection("MongoDb").Get<MongoDbOptions>() ?? new();
builder.Services.AddSingleton(mongoDb);
builder.Services.AddSingleton<IMongoClient>(_ =>
{
    mongoDb.Validate();
    var settings = MongoClientSettings.FromConnectionString(mongoDb.ConnectionString);
    settings.ServerSelectionTimeout = TimeSpan.FromSeconds(3);
    settings.ConnectTimeout = TimeSpan.FromSeconds(3);
    settings.SocketTimeout = TimeSpan.FromSeconds(5);
    return new MongoClient(settings);
});
builder.Services.AddSingleton<IMongoDatabase>(services =>
    services.GetRequiredService<IMongoClient>().GetDatabase(mongoDb.DatabaseName));
builder.Services.AddSingleton<IProgressHistoryRepository, ProgressHistoryRepository>();
builder.Services.AddSingleton(rabbitMq);
builder.Services.Configure<MinioOptions>(builder.Configuration.GetSection("Minio"));
var minio = builder.Configuration.GetSection("Minio").Get<MinioOptions>()
        ?? throw new InvalidOperationException("MinIO configuration is missing");
builder.Services.AddSingleton<IMinioClient>(sp =>
{
    var minioClient = new MinioClient()
        .WithEndpoint(minio.Endpoint)
        .WithCredentials(minio.AccessKey, minio.SecretKey);
    if (minio.UseSSL)
        minioClient = minioClient.WithSSL();
    return minioClient.Build();
});
builder.Services.AddScoped<IFileStorage, MinioFileStorage>();
builder.Services.AddScoped<ITopicCompletionOutbox, TopicCompletionOutbox>();
builder.Services.AddScoped<ITopicCompletedHandler, TopicCompletedHandler>();
builder.Services.AddScoped<ITopicCompletedProcessor, TopicCompletedProcessor>();
if (rabbitMq.Enabled)
{
    rabbitMq.Validate();
    mongoDb.Validate();
    builder.Services.AddSingleton<RabbitMqClient>();
    builder.Services.AddSingleton<ITopicCompletedPublisher>(services => services.GetRequiredService<RabbitMqClient>());
    builder.Services.AddScoped<OutboxDispatcher>();
    builder.Services.AddHostedService<OutboxWorker>();
    builder.Services.AddHostedService<TopicCompletedConsumer>();
}
var app = builder.Build();

if (builder.Configuration.GetValue("Database:MigrateOnly", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    return;
}


if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();
app.UseCors("Frontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapAuthEndpoints();
app.MapStudyTaskEndpoints();
app.MapNotificationEndpoints();
app.MapFileEndpoints();
app.MapReportEndpoints();
app.MapProgressHistoryEndpoints();
app.MapGraphCatalogEndpoints();
app.MapGraphTopicEndpoints();
app.MapNoteEndpoints();
app.MapCustomFieldEndpoints();
app.MapTopicChatEndpoints();

app.MapGet("/api/health", () =>
    {
        return Results.Ok(new
        {
            Status = "Healthy",
            Application = "StudyGraph API"
        });
    })
    .WithName("GetHealth")
    .WithTags("Health")
    .WithSummary("Check API health");

app.Run();

public partial class Program { }
