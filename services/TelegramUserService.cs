using System.Data;
using MqttBrokerSegurityPonciano.Models;
using MySql.Data.MySqlClient;
using Microsoft.Extensions.Logging;

namespace MqttBrokerSegurityPonciano.Services
{
    /// <summary>
    /// Servicio para acceder a datos de usuarios de Telegram
    /// </summary>
    public class TelegramUserService
    {
        
        private readonly DatabaseService _db;
        private readonly ILogger<TelegramUserService> _logger;

        public TelegramUserService( 
            DatabaseService db,
            ILogger<TelegramUserService> logger)  // 👈 Agregamos ILogger
        {
           
            _db = db;
            _logger = logger;
        }

        /// <summary>
        /// Obtiene un usuario por su chat_id de Telegram
        /// </summary>
        public async Task<UserInfo?> GetUserByChatIdAsync(string chatId)
        {
            try
            {
                using var conn = _db.GetConnection();
                await conn.OpenAsync();

                string sql = @"
                    SELECT 
                        u.id,
                        u.is_active,
                        d.full_name
                    FROM users u
                    LEFT JOIN user_data d ON d.user_id = u.id
                    WHERE u.telegram_chat_id = @chatId
                    LIMIT 1";

                using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@chatId", chatId);

                using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    var user = new UserInfo
                    {
                        Id = reader.GetInt32("id"),
                        IsActive = reader.GetBoolean("is_active"),
                        FullName = reader.IsDBNull(reader.GetOrdinal("full_name")) 
                            ? null 
                            : reader.GetString("full_name")
                    };
                    
                    _logger.LogDebug("✅ Usuario encontrado: {userId} - {chatId}", user.Id, chatId);
                    return user;
                }

                _logger.LogDebug("ℹ️ Usuario no encontrado para chat_id: {chatId}", chatId);
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error buscando usuario por chat_id: {chatId}", chatId);
                return null;
            }
        }

        /// <summary>
        /// Verifica si un usuario está activo por su chat_id
        /// </summary>
        public async Task<bool> IsUserActiveAsync(string chatId)
        {
            try
            {
                var user = await GetUserByChatIdAsync(chatId);
                bool isActive = user?.IsActive ?? false;
                
                _logger.LogDebug("ℹ️ Usuario {chatId} está {estado}", 
                    chatId, isActive ? "activo" : "inactivo");
                
                return isActive;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error verificando usuario activo: {chatId}", chatId);
                return false;
            }
        }

        /// <summary>
        /// Obtiene un invitado por su chat_id de Telegram
        /// </summary>
        public async Task<Guest?> GetGuestByChatIdAsync(string chatId)
        {
            try
            {
                using var conn = _db.GetConnection();
                await conn.OpenAsync();

                string sql = @"
                    SELECT telegram_chat_id, owner_user_id, name, can_control, can_receive_alerts
                    FROM guests
                    WHERE telegram_chat_id = @chatId
                    LIMIT 1";

                using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@chatId", chatId);

                using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    var guest = new Guest
                    {
                        TelegramChatId = reader.GetInt64("telegram_chat_id"),
                        OwnerUserId = reader.GetInt32("owner_user_id"),
                        Name = reader.GetString("name"),
                        CanControl = reader.GetBoolean("can_control"),
                        CanReceiveAlerts = reader.GetBoolean("can_receive_alerts")
                    };
                    
                    _logger.LogDebug("✅ Invitado encontrado: {name} - dueño {ownerId}", 
                        guest.Name, guest.OwnerUserId);
                    
                    return guest;
                }

                _logger.LogDebug("ℹ️ Invitado no encontrado para chat_id: {chatId}", chatId);
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error buscando invitado por chat_id: {chatId}", chatId);
                return null;
            }
        }

        /// <summary>
        /// Obtiene un usuario por su ID numérico
        /// </summary>
        public async Task<UserInfo?> GetUserByIdAsync(int userId)
        {
            try
            {
                using var conn = _db.GetConnection();
                await conn.OpenAsync();

                string sql = @"
                    SELECT u.id, u.is_active, d.full_name
                    FROM users u
                    LEFT JOIN user_data d ON d.user_id = u.id
                    WHERE u.id = @userId
                    LIMIT 1";

                using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@userId", userId);

                using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    var user = new UserInfo
                    {
                        Id = reader.GetInt32("id"),
                        IsActive = reader.GetBoolean("is_active"),
                        FullName = reader.IsDBNull(reader.GetOrdinal("full_name")) 
                            ? null 
                            : reader.GetString("full_name")
                    };
                    
                    _logger.LogDebug("✅ Usuario encontrado por ID: {userId} - {name}", 
                        userId, user.FullName ?? "sin nombre");
                    
                    return user;
                }

                _logger.LogDebug("ℹ️ Usuario no encontrado por ID: {userId}", userId);
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error buscando usuario por ID: {userId}", userId);
                return null;
            }
        }
    }

    /// <summary>
    /// Información básica de un usuario
    /// </summary>
    public class UserInfo
    {
        public int Id { get; set; }
        public bool IsActive { get; set; }
        public string? FullName { get; set; }
        
        public override string ToString() => $"{FullName ?? "Usuario"} (ID: {Id}) - {(IsActive ? "activo" : "inactivo")}";
    }
}