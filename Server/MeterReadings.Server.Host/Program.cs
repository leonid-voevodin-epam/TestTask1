using MeterReadings.Server.BL.Abstractions;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace MeterReadings.Server.Host;

public class Program
{
    private const int _1Gb = 1 * 1024 * 1024 * 1024;

    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateSlimBuilder(args);

        builder.Services.Configure<FormOptions>(options =>
        {
            options.MultipartBodyLengthLimit = _1Gb;
        });
        builder.Services.Configure<KestrelServerOptions>(options =>
        {
            options.Limits.MaxRequestBodySize = _1Gb;
        });

        RegisterServices(builder.Services, builder.Configuration.GetConnectionString("MeterReadings") ?? string.Empty);

        var app = builder.Build();

        app.UseCors();

        app.MapPost("/meter-reading-uploads", async (IFormFile csvFile, IFileProcessor fileProcessor, HttpContext httpContext) =>
        {
            var request = httpContext.Request;

            if (!request.HasFormContentType
                || request.Form.Files.Count == 0)
            {
                return Results.BadRequest("No file uploaded");
            }

            var file = request.Form.Files[0];
            if (file == null
                || file.Length == 0)
            {
                return Results.BadRequest("File is empty");
            }

            var cancellationToken = httpContext.RequestAborted;
            var result = await fileProcessor.Process(csvFile.OpenReadStream(), cancellationToken);
            return TypedResults.Ok(result);
        }).DisableAntiforgery();

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
            app.UseSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/openapi/v1.json", "v1");
            });
        }

        app.Run();
    }

    internal static void RegisterServices(IServiceCollection services, string connectionString)
    {
        services.AddDatabaseLayer(connectionString);
        services.AddBusinessLogicLayer();
        services.AddOpenApi();
        services.AddLogging(builder => builder.AddConsole());
        services.AddCors(options =>
        {
            options.AddDefaultPolicy(
                policy =>
                {
                    policy.AllowAnyHeader()
                        .AllowAnyOrigin()
                        .AllowAnyMethod();
                });
        });
    }
}
