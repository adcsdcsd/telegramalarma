using System;
using System.Text;
using System.Threading.Tasks;
using MQTTnet;
using MQTTnet.Client;
using MqttBrokerSegurityPonciano.Models;
using MqttBrokerSegurityPonciano.Controllers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;

namespace MqttBrokerSegurityPonciano.Services
{
    /// <summary>
    /// Servicio para manejar la conexión MQTT con HiveMQ
    /// </summary>
    public class MqttService
    {
        private IMqttClient? _client;
        private MqttClientOptions? _options;
        private Func<Mqtttopic, Task>? _onMessageReceived;
        private readonly SemaphoreSlim _connectLock = new SemaphoreSlim(1, 1);
        private readonly ILogger<MqttService> _logger;
        private readonly IConfiguration _configuration;
        private readonly string _brokerHost;
        private readonly int _brokerPort;

        public MqttService(
            ILogger<MqttService> logger,
            IConfiguration configuration)
        {
            _logger = logger;
            _configuration = configuration;
            
            // Cargar configuración desde appsettings.json
            _brokerHost = _configuration["Mqtt:Host"] ?? "broker.hivemq.com";
            _brokerPort = _configuration.GetValue<int>("Mqtt:Port", 1883);
            
            _logger.LogInformation("📡 MQTT Service creado con broker: {host}:{port}", _brokerHost, _brokerPort);
        }

        public async Task StartAsync(Func<Mqtttopic, Task> onMessageReceived)
        {
            _onMessageReceived = onMessageReceived;
            
            var factory = new MqttFactory();
            _client = factory.CreateMqttClient();

            _options = new MqttClientOptionsBuilder()
                .WithTcpServer(_brokerHost, _brokerPort)
                .WithClientId($"backend-{Guid.NewGuid()}")
                .WithCleanSession()
                .WithKeepAlivePeriod(TimeSpan.FromSeconds(30))
                .WithWillTopic("Segurity/status")
                .WithWillPayload("offline")
                .WithWillQualityOfServiceLevel(MQTTnet.Protocol.MqttQualityOfServiceLevel.AtLeastOnce)
                .Build();

            // Manejador de desconexión
            _client.DisconnectedAsync += async e =>
            {
                _logger.LogWarning("⚠ Cliente MQTT desconectado. Razón: {reason}", e.Reason);
                _logger.LogInformation("🔄 Iniciando reconexión...");
                await ConnectWithRetryAsync();
            };

            _client.ApplicationMessageReceivedAsync += OnMessageReceived;

            // Iniciar conexión inicial
            await ConnectWithRetryAsync();
        }

        private async Task ConnectWithRetryAsync()
        {
            // Evitar múltiples intentos simultáneos
            if (!await _connectLock.WaitAsync(0))
            {
                _logger.LogDebug("⚠ Ya hay un intento de conexión en curso");
                return;
            }

            try
            {
                int attempt = 0;
                while (true)
                {
                    attempt++;
                    try
                    {
                        _logger.LogInformation("🔌 Intento de conexión #{attempt} a {host}:{port}...", 
                            attempt, _brokerHost, _brokerPort);
                        
                        await _client!.ConnectAsync(_options);
                        
                        _logger.LogInformation("✅ Conectado a HiveMQ (intento {attempt} exitoso)", attempt);
                        
                        // Suscribirse después de conectar
                        await _client.SubscribeAsync("Segurity/+/+/+");
                        _logger.LogInformation("📡 Suscrito a Segurity/+/+/+");
                        
                        return; // ¡ÉXITO! Salir del bucle
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "❌ Intento {attempt} falló", attempt);
                        
                        // Tiempo de espera progresivo: 5s, 10s, 15s, 20s... (máx 60s)
                        int waitTime = Math.Min(5000 * attempt, 60000);
                        _logger.LogInformation("⏳ Esperando {waitTime} segundos antes del reintento...", waitTime/1000);
                        await Task.Delay(waitTime);
                        
                        // Continuamos el bucle, intentando de nuevo
                    }
                }
            }
            finally
            {
                _connectLock.Release();
            }
        }

        private async Task OnMessageReceived(MqttApplicationMessageReceivedEventArgs e)
        {
            try
            {
                var topic = e.ApplicationMessage.Topic;
                var payloadBytes = e.ApplicationMessage.PayloadSegment.ToArray();
                var payload = Encoding.UTF8.GetString(payloadBytes);

                // Logs más limpios pero informativos
                _logger.LogInformation("==========================================");
                _logger.LogInformation("🔥 [MQTT RECIBIDO] {time:HH:mm:ss}", DateTime.Now);
                _logger.LogInformation("📨 Topic: {topic}", topic);
                _logger.LogInformation("📨 Payload: {payload}", payload);
                _logger.LogInformation("==========================================");

                var parts = topic.Split('/');

                if (parts.Length != 4 || parts[0] != "Segurity")
                {
                    _logger.LogWarning("⚠ Topic ignorado (formato inválido): {topic}", topic);
                    return;
                }

                var message = new Mqtttopic
                {
                    ClientId = parts[1],
                    PropertyId = parts[2],
                    Place = parts[3],
                    Payload = payload
                };

                if (_onMessageReceived != null)
                {
                    _logger.LogDebug("⏩ Enviando mensaje a MessageProcessorService");
                    await _onMessageReceived(message);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error procesando mensaje MQTT");
            }
        }

        public async Task PublishAsync(string topic, string payload, bool retain = false)
        {
            if (_client == null)
            {
                _logger.LogWarning("⚠ Cliente MQTT no inicializado, no se puede publicar");
                return;
            }

            // Si no está conectado, intentar reconectar
            if (!_client.IsConnected)
            {
                _logger.LogWarning("⚠ Cliente desconectado. Intentando reconectar antes de publicar...");
                _ = Task.Run(async () => await ConnectWithRetryAsync());
                
                // Esperar un poco a que conecte (máx 3 segundos)
                for (int i = 0; i < 30; i++)
                {
                    await Task.Delay(100);
                    if (_client.IsConnected)
                        break;
                }
                
                if (!_client.IsConnected)
                {
                    _logger.LogError("❌ No se pudo reconectar, mensaje perdido: {topic}", topic);
                    return;
                }
            }

            try
            {
                var message = new MqttApplicationMessageBuilder()
                    .WithTopic(topic)
                    .WithPayload(payload)
                    .WithQualityOfServiceLevel(MQTTnet.Protocol.MqttQualityOfServiceLevel.AtLeastOnce)
                    .WithRetainFlag(retain)
                    .Build();

                await _client.PublishAsync(message);
                _logger.LogInformation("📤 Publicado en topic: {topic} = {payload}", topic, payload);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error publicando en {topic}", topic);
                // Intentar reconectar para el próximo mensaje
                _ = Task.Run(async () => await ConnectWithRetryAsync());
            }
        }

        /// <summary>
        /// Verifica si el cliente está conectado
        /// </summary>
        public bool IsConnected => _client?.IsConnected ?? false;
    }
}