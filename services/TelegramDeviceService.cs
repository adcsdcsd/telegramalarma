using MySql.Data.MySqlClient;
using MqttBrokerSegurityPonciano.Models;
using Microsoft.Extensions.Logging;
using System.Data;

namespace MqttBrokerSegurityPonciano.Services
{
    /// <summary>
    /// Servicio para manejar dispositivos desde Telegram y Mini App
    /// </summary>
    public class TelegramDeviceService
    {
        private readonly DatabaseService _db;
        private readonly MqttService _mqtt;
        private readonly ILogger<TelegramDeviceService> _logger;

        public TelegramDeviceService(
            DatabaseService db, 
            MqttService mqtt,
            ILogger<TelegramDeviceService> logger)  // 👈 Agregamos ILogger
        {
            _db = db;
            _mqtt = mqtt;
            _logger = logger;
        }

        /// <summary>
        /// Obtiene los dispositivos de un usuario
        /// </summary>
        public async Task<List<DeviceInfo>> GetDevicesByUserIdAsync(int userId)
        {
            var devices = new List<DeviceInfo>();

            try
            {
                using var conn = _db.GetConnection();
                await conn.OpenAsync();

                string sql = @"
                    SELECT id, site, place, is_active      
                    FROM devices
                    WHERE user_id = @userId
                    ORDER BY place";

                using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@userId", userId);

                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    devices.Add(new DeviceInfo
                    {
                        Id = reader.GetInt32("id"),
                        Site = reader.GetString("site"),
                        Place = reader.GetString("place"),
                        IsActive = reader.GetBoolean("is_active")
                    });
                }

                _logger.LogDebug("📊 Usuario {userId} tiene {count} dispositivos", userId, devices.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error obteniendo dispositivos para usuario {userId}", userId);
            }

            return devices;
        }

        /// <summary>
        /// Activa o desactiva TODOS los dispositivos de un usuario
        /// </summary>
        public async Task<(int affected, string[] topics, string payload)> ActivateAllDevicesAsync(int userId, bool activar)
        {
            var topics = new List<string>();
            
            try
            {
                using var conn = _db.GetConnection();
                await conn.OpenAsync();

                // 1. Obtener todos los dispositivos del usuario
                string getDevicesSql = "SELECT id, place FROM devices WHERE user_id = @userId";
                var dispositivos = new List<(int id, string place)>();
                
                using (var getCmd = new MySqlCommand(getDevicesSql, conn))
                {
                    getCmd.Parameters.AddWithValue("@userId", userId);
                    using var reader = await getCmd.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                    {
                        dispositivos.Add((reader.GetInt32("id"), reader.GetString("place")));
                    }
                }

                // 2. Actualizar la base de datos
                string updateSql = @"
                    UPDATE devices 
                    SET is_active = @isActive
                    WHERE user_id = @userId";

                using var updateCmd = new MySqlCommand(updateSql, conn);
                updateCmd.Parameters.AddWithValue("@isActive", activar);
                updateCmd.Parameters.AddWithValue("@userId", userId);

                int affected = await updateCmd.ExecuteNonQueryAsync();
                string payload = activar ? "online" : "offline";

                // 3. Publicar MQTT para CADA dispositivo
                foreach (var dispositivo in dispositivos)
                {
                    string topic = $"Segurity/{userId}/{dispositivo.id}/{dispositivo.place}";
                    await _mqtt.PublishAsync(topic, payload);
                    topics.Add(topic);
                    
                    _logger.LogDebug("📤 Publicado {payload} en {topic}", payload, topic);
                }

                _logger.LogInformation("✅ {count} dispositivos {accion} para usuario {userId}", 
                    dispositivos.Count, activar ? "activados" : "desactivados", userId);

                return (affected, topics.ToArray(), payload);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error activando/desactivando dispositivos para usuario {userId}", userId);
                return (0, Array.Empty<string>(), "");
            }
        }

        /// <summary>
        /// Activa o desactiva UN SOLO dispositivo
        /// </summary>
        public async Task<(int affected, string topic, string payload)> ActivateSingleDeviceAsync(int deviceId, int userId, bool activar)
        {
            try
            {
                using var conn = _db.GetConnection();
                await conn.OpenAsync();

                // 1. Obtener el lugar del dispositivo
                string getPlaceSql = "SELECT place FROM devices WHERE id = @deviceId AND user_id = @userId";
                string? place = null;
                
                using (var getCmd = new MySqlCommand(getPlaceSql, conn))
                {
                    getCmd.Parameters.AddWithValue("@deviceId", deviceId);
                    getCmd.Parameters.AddWithValue("@userId", userId);
                    
                    var result = await getCmd.ExecuteScalarAsync();
                    place = result?.ToString();
                }

                if (string.IsNullOrEmpty(place))
                {
                    _logger.LogWarning("⚠️ Dispositivo {deviceId} no encontrado para usuario {userId}", 
                        deviceId, userId);
                    return (0, "", "");
                }

                // 2. Actualizar la base de datos
                string updateSql = @"
                    UPDATE devices 
                    SET is_active = @isActive
                    WHERE id = @deviceId AND user_id = @userId";

                using var updateCmd = new MySqlCommand(updateSql, conn);
                updateCmd.Parameters.AddWithValue("@isActive", activar);
                updateCmd.Parameters.AddWithValue("@deviceId", deviceId);
                updateCmd.Parameters.AddWithValue("@userId", userId);

                int affected = await updateCmd.ExecuteNonQueryAsync();

                // 3. Publicar MQTT
                string topic = $"Segurity/{userId}/{deviceId}/{place}";
                string payload = activar ? "online" : "offline";

                if (affected > 0)
                {
                    await _mqtt.PublishAsync(topic, payload);
                    _logger.LogInformation("📤 Dispositivo {deviceId} {accion} - {topic}", 
                        deviceId, activar ? "activado" : "desactivado", topic);
                }

                return (affected, topic, payload);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error activando/desactivando dispositivo {deviceId} para usuario {userId}", 
                    deviceId, userId);
                return (0, "", "");
            }
        }

        /// <summary>
        /// Modelo para dispositivos
        /// </summary>
        public class DeviceInfo
        {
            public int Id { get; set; }
            public string Site { get; set; } = string.Empty; 
            public string Place { get; set; } = string.Empty;
            public bool IsActive { get; set; }
            
            public override string ToString() => $"{Place} ({Site}) - {(IsActive ? "ACTIVO" : "INACTIVO")}";
        }
    }
}