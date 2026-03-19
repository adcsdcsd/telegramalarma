using MqttBrokerSegurityPonciano;
using MqttBrokerSegurityPonciano.Services;
using MqttBrokerSegurityPonciano.Controllers;
using MqttBrokerSegurityPonciano.Services.Interfaces;  // 👈 IMPORTANTE: usar este namespace
using WTelegram;
using TL;

var builder = WebApplication.CreateBuilder(args);

// ===================== SERVICIOS COMPARTIDOS =====================
builder.Services.AddSingleton<DatabaseService>();
builder.Services.AddSingleton<UserAccessService>();
builder.Services.AddSingleton<MqttService>();

// ===================== SERVICIOS PARA TELEGRAM =====================
builder.Services.AddSingleton<TelegramUserService>();
builder.Services.AddSingleton<TelegramDeviceService>();

// 👷 CORREGIDO: Usando la interfaz del namespace correcto
builder.Services.AddSingleton<ITelegramClientManager, TelegramClientManager>();

builder.Services.AddSingleton<TelegramCallService>();
builder.Services.AddSingleton<ITelegramCallService, TelegramCallService>();
builder.Services.AddHostedService(sp => (TelegramCallService)sp.GetRequiredService<TelegramCallService>());

builder.Services.AddSingleton<ITelegramService, TelegramService>();
builder.Services.AddSingleton<TelegramService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<TelegramService>());

// ===================== SERVICIOS PARA WORKER MQTT =====================
builder.Services.AddHostedService<Worker>();

// ===================== SERVICIOS PARA MINI APP =====================
builder.Services.AddScoped<MiniAppAuthService>();
builder.Services.AddControllers();
builder.Services.AddSingleton<IMessageProcessor, MessageProcessorService>();

// ===================== CONSTRUIR LA APP =====================
var app = builder.Build();

app.UseHttpsRedirection();
app.UseStaticFiles();
app.MapControllers();

app.Run();