using MqttBrokerSegurityPonciano.Models;
using MqttBrokerSegurityPonciano.Services;
using MqttBrokerSegurityPonciano.Services.Interfaces;

namespace MqttBrokerSegurityPonciano
{
    public class Worker : BackgroundService
    {
        private readonly ILogger<Worker> _logger;
        private readonly MqttService _mqtt;
        private readonly IMessageProcessor _messageProcessor;

        public Worker(
            ILogger<Worker> logger,
            MqttService mqtt,
            IMessageProcessor messageProcessor)
        {
            _logger = logger;
            _mqtt = mqtt;
            _messageProcessor = messageProcessor;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("🚀 Worker iniciado - Esperando mensajes MQTT...");

            await _mqtt.StartAsync(async msg =>
            {
                try
                {
                    // 🔹 CORREGIDO: Usar las propiedades que SÍ existen
                    _logger.LogDebug("📥 MQTT: Cliente={client} Prop={prop} Lugar={place} Payload={payload}", 
                        msg.ClientId, msg.PropertyId, msg.Place, msg.Payload);

                    await _messageProcessor.ProcessMessageAsync(msg);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "❌ Error procesando mensaje MQTT");
                }
            });

            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(1000, stoppingToken);
            }
        }
    }
}