using MqttBrokerSegurityPonciano.Controllers;
using MqttBrokerSegurityPonciano.Models;
using MqttBrokerSegurityPonciano.Services.Interfaces;
using MySql.Data.MySqlClient;

namespace MqttBrokerSegurityPonciano.Services
{
    public class MessageProcessorService : IMessageProcessor
    {
        private readonly ILogger<MessageProcessorService> _logger;
        private readonly DatabaseService _db;
        private readonly UserAccessService _access;
        private readonly ITelegramService _telegram;
        private readonly ITelegramCallService _callService;
        private readonly MqttService _mqtt;

        public MessageProcessorService(
            ILogger<MessageProcessorService> logger,
            DatabaseService db,
            UserAccessService access,
            ITelegramService telegram,
            ITelegramCallService callService,
            MqttService mqtt)
        {
            _logger = logger;
            _db = db;
            _access = access;
            _telegram = telegram;
            _callService = callService;
            _mqtt = mqtt;

            // 👇 SIMULACIÓN: 1 minuto después de iniciar, envía una alerta de prueba
            Task.Run(async () =>
            {
                await Task.Delay(30000); // 60 segundos = 1 minuto
                
                _logger.LogInformation("🧪🧪🧪 SIMULANDO ALERTA DE MOVIMIENTO DE PRUEBA 🧪🧪🧪");
                
                var msgSimulado = new Mqtttopic
                {
                    ClientId = "2",
                    PropertyId = "6", // ID del dispositivo 2 (COMEDOR)
                    Place = "COMEDOR",
                    Payload = "motion"
                };
                
                // Procesar como si hubiera llegado un mensaje real
                await ProcessMessageAsync(msgSimulado);
            });
        }

        public async Task ProcessMessageAsync(Mqtttopic message)
        {
            int userId = int.Parse(message.ClientId);
            int deviceId = int.Parse(message.PropertyId);
            string topic = $"Segurity/{message.ClientId}/{message.PropertyId}/{message.Place}";
            string payloadLower = message.Payload.ToLower();

            _logger.LogInformation("🔧 Procesando mensaje: {payload} para dispositivo {deviceId}", 
                payloadLower, deviceId);

            switch (payloadLower)
            {
                case "online":
                case "offline":
                    await ProcessStateUpdate(message, userId, deviceId, payloadLower == "online");
                    break;

                case "motion":
                    await ProcessMotionAlert(message, userId, deviceId);
                    break;

                case "heartbeat":
                    await ProcessHeartbeat(message, userId, deviceId);
                    break;

                case "activated":
                case "deactivated":
                    _logger.LogInformation("✅ Dispositivo {deviceId} reporta {status}", 
                        deviceId, payloadLower);
                    break;

                case "offline_lwt":
                    await ProcessUnexpectedOffline(message, userId, deviceId);
                    break;

                default:
                    _logger.LogWarning("⚠️ Tipo de mensaje desconocido: {payload}", payloadLower);
                    break;
            }
        }

        private async Task ProcessStateUpdate(Mqtttopic message, int userId, int deviceId, bool activo)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();

            string sql = @"
                UPDATE devices 
                SET is_active = @activo
                WHERE id = @deviceId AND user_id = @userId AND is_active != @activo";

            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@activo", activo);
            cmd.Parameters.AddWithValue("@deviceId", deviceId);
            cmd.Parameters.AddWithValue("@userId", userId);

            int affected = await cmd.ExecuteNonQueryAsync();

            await MiniAppController.NotificarCambio(deviceId, message.Place, activo);

            if (affected > 0)
            {
                _logger.LogInformation("✅ Dispositivo {deviceId} actualizado a {activo}", deviceId, activo);
            }
            else
            {
                _logger.LogInformation("ℹ️ Dispositivo {deviceId} ya estaba en {activo}", deviceId, activo);
            }
        }

        private async Task ProcessMotionAlert(Mqtttopic message, int userId, int deviceId)
        {
            _logger.LogInformation("🚨 ALERTA DE MOVIMIENTO detectada en {lugar} para usuario {userId}", 
                message.Place, userId);

            // 1. Verificar si el usuario está activo
            if (!await IsUserActiveAsync(userId))
            {
                _logger.LogWarning("⚠️ Usuario {userId} inactivo - ignorando alerta", userId);
                return;
            }

            // 2. Verificar si dispositivo está activo
            if (!await IsDeviceActive(deviceId, userId))
            {
                _logger.LogWarning("⚠️ Dispositivo {deviceId} inactivo - ignorando alerta", deviceId);
                return;
            }

            // 3. Obtener chat_id para mensaje de Telegram
            long? chatId = await GetUserChatId(userId);
            if (chatId.HasValue)
            {
                string alerta = $@"🚨 *ALERTA DE MOVIMIENTO* 🚨
📍 *Lugar:* {message.Place}
📟 *Dispositivo:* {deviceId}
⏱️ *Hora:* {DateTime.Now:HH:mm:ss}";

                await _telegram.SendMessageAsUserAsync(chatId.Value, alerta);
                _logger.LogInformation("✅ Mensaje de alerta enviado por Telegram");
            }

            // 4. ¡HACER LA LLAMADA!
            if (_callService != null)
            {
                _logger.LogInformation("📞 Iniciando llamada telefónica...");
                
                _ = Task.Run(async () => 
                {
                    var result = await _callService.MakePhoneRingAsync(userId, message.Place);
                    if (result)
                        _logger.LogInformation("✅ Llamada completada");
                    else
                        _logger.LogWarning("⚠️ No se pudo realizar la llamada");
                });
            }
        }

        private async Task ProcessHeartbeat(Mqtttopic message, int userId, int deviceId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();

            string sql = @"
                UPDATE devices 
                SET last_seen = NOW()
                WHERE id = @deviceId AND user_id = @userId";

            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@deviceId", deviceId);
            cmd.Parameters.AddWithValue("@userId", userId);

            await cmd.ExecuteNonQueryAsync();
            _logger.LogDebug("💓 Heartbeat de dispositivo {deviceId}", deviceId);
        }

        private async Task ProcessUnexpectedOffline(Mqtttopic message, int userId, int deviceId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();

            string sql = @"
                UPDATE devices 
                SET is_active = FALSE
                WHERE id = @deviceId AND user_id = @userId AND is_active = TRUE";

            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@deviceId", deviceId);
            cmd.Parameters.AddWithValue("@userId", userId);

            int affected = await cmd.ExecuteNonQueryAsync();

            if (affected > 0)
            {
                _logger.LogWarning("🔴 Dispositivo {deviceId} se desconectó inesperadamente", deviceId);
                await MiniAppController.NotificarCambio(deviceId, message.Place, false);
            }
        }

        private async Task<bool> IsDeviceActive(int deviceId, int userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();

            string sql = "SELECT is_active FROM devices WHERE id = @deviceId AND user_id = @userId";
            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@deviceId", deviceId);
            cmd.Parameters.AddWithValue("@userId", userId);

            var result = await cmd.ExecuteScalarAsync();
            return result != null && Convert.ToBoolean(result);
        }

        private async Task<bool> IsUserActiveAsync(int userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();

            string sql = "SELECT is_active FROM users WHERE id = @userId";
            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@userId", userId);

            var result = await cmd.ExecuteScalarAsync();
            return result != null && Convert.ToBoolean(result);
        }

        private async Task<long?> GetUserChatId(int userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();

            string sql = "SELECT telegram_chat_id FROM users WHERE id = @userId";
            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@userId", userId);

            var result = await cmd.ExecuteScalarAsync();
            return result == null || result == DBNull.Value ? null : Convert.ToInt64(result);
        }
    }
}