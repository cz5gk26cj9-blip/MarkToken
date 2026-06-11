using DotnetTonClient.Services;
using Microsoft.OpenApi.Models;
using DotNetEnv;

// Загружаем переменные окружения из .env файла
Env.Load();

var builder = WebApplication.CreateBuilder(args);

// Добавляем сервисы
builder.Services.AddControllers();
builder.Services.AddSingleton<WalletService>();
builder.Services.AddSingleton<CallbackPoller>();

// Добавляем Swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Mark Token API",
        Version = "v1",
        Description = "API для покупки токенов mark-token с отслеживанием колбеков"
    });

    // Добавляем XML комментарии для документации
    var xmlFile = $"{System.Reflection.Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath);
    }
});

var app = builder.Build();

// Включаем Swagger UI
app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "Mark Token API v1");
    options.RoutePrefix = "swagger";
});

app.MapControllers();

// Запускаем поллер колбеков
var poller = app.Services.GetRequiredService<CallbackPoller>();
Console.WriteLine("Запуск CallbackPoller...");

app.Run();
