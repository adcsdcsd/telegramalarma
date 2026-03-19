using System;
using System.Threading.Tasks;
using MySql.Data.MySqlClient;
using Microsoft.Extensions.Logging;

namespace MqttBrokerSegurityPonciano.Services
{
    /// <summary>
    /// Servicio para manejar el acceso y datos de usuarios
    /// </summary>
    public class UserAccessService
    {
        private readonly DatabaseService _db;
        private readonly ILogger<UserAccessService> _logger;

        public UserAccessService(
            DatabaseService db,
            ILogger<UserAccessService> logger) // 👈 Agregamos logger
        {
            _db = db;
            _logger = logger;
        }

        /// <summary>
        /// Valida si un usuario está activo
        /// </summary>
        public async Task<bool> IsUserActiveAsync(int userId)
        {
            try
            {
                using var conn = _db.GetConnection();
                await conn.OpenAsync();

                string sql = @"
                    SELECT is_active
                    FROM users
                    WHERE id = @userId
                    LIMIT 1";

                using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@userId", userId);

                var result = await cmd.ExecuteScalarAsync();

                if (result == null)
                {
                    _logger.LogWarning("⚠️ Usuario {userId} no encontrado", userId);
                    return false;
                }

                bool isActive = Convert.ToBoolean(result);
                _logger.LogDebug("Usuario {userId} está {estado}", userId, isActive ? "activo" : "inactivo");
                
                return isActive;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error verificando usuario {userId}", userId);
                return false; // Por seguridad, si hay error, denegamos acceso
            }
        }

        /// <summary>
        /// Obtiene el chat_id de Telegram de un usuario activo
        /// </summary>
        public async Task<long?> GetUserChatIdAsync(int userId)
        {
            try
            {
                using var conn = _db.GetConnection();
                await conn.OpenAsync();

                string sql = @"
                    SELECT telegram_chat_id 
                    FROM users 
                    WHERE id = @userId 
                    AND is_active = 1
                    LIMIT 1";

                using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@userId", userId);

                var result = await cmd.ExecuteScalarAsync();

                if (result == null || result == DBNull.Value)
                {
                    _logger.LogDebug("Usuario {userId} no tiene chat_id o está inactivo", userId);
                    return null;
                }

                long chatId = Convert.ToInt64(result);
                _logger.LogDebug("Chat_id para usuario {userId}: {chatId}", userId, chatId);
                
                return chatId;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error obteniendo chat_id para usuario {userId}", userId);
                return null;
            }
        }

        /// <summary>
        /// Versión síncrona para compatibilidad (si es necesaria)
        /// </summary>
        public bool IsUserActive(int userId)
        {
            return IsUserActiveAsync(userId).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Versión síncrona para compatibilidad
        /// </summary>
        public long? GetUserChatId(int userId)
        {
            return GetUserChatIdAsync(userId).GetAwaiter().GetResult();
        }
    }
}