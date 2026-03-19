using MqttBrokerSegurityPonciano.Services.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;
using WTelegram;
using TL;
using System.Collections.Concurrent;

namespace MqttBrokerSegurityPonciano.Services
{
    public class TelegramCallService : ITelegramCallService, IHostedService
    {
        private readonly ILogger<TelegramCallService> _logger;
        private readonly IConfiguration _config;
        private readonly DatabaseService _db;
        private readonly ITelegramClientManager _clientManager; 
        private Client? _client;
        
        private readonly ConcurrentDictionary<long, TaskCompletionSource<bool>> _pendingCalls = new();

         // 👇 IMPLEMENTACIÓN PÚBLICA DE LA PROPIEDAD (DEBE ESTAR AQUÍ)
        public bool IsAuthenticated => _clientManager.IsAuthenticated;
        public TelegramCallService(
            ILogger<TelegramCallService> logger,
            IConfiguration config,
            DatabaseService db,
            ITelegramClientManager clientManager)  // 👈 NUEVO
        {
            _logger = logger;
            _config = config;
            _db = db;
            _clientManager = clientManager;
        }

        public async Task<bool> MakePhoneRingAsync(int userId, string lugar)
        {
            try
            {
                _logger.LogInformation("📞 Iniciando llamada para usuario {userId} en {lugar}", userId, lugar);

                long? telegramUserId = await GetTelegramUserId(userId);
                if (!telegramUserId.HasValue)
                {
                    _logger.LogWarning("⚠️ Usuario {userId} no tiene telegram_chat_id", userId);
                    return false;
                }

                // 🔴 OBTENER CLIENTE DEL MANAGER
                _client = await _clientManager.GetClientAsync();
                
                var (realUserId, accessHash) = await GetUserInfo(telegramUserId.Value);
                if (realUserId == 0 || accessHash == 0)
                {
                    _logger.LogWarning("⚠️ No se pudo obtener información para usuario {telegramUserId}", telegramUserId);
                    return false;
                }

                _logger.LogInformation($"✅ Usuario real ID: {realUserId}, AccessHash: {accessHash}");

                var result = await _client.MakePhoneRingAsync(realUserId, accessHash);
                
                _logger.LogInformation("✅ Llamada iniciada para usuario {userId}", userId);
                return result;
            }
            catch (TimeoutException)
            {
                _logger.LogError("⏰ Tiempo de espera agotado (60s) esperando autenticación");
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error en MakePhoneRingAsync para usuario {userId}", userId);
                return false;
            }
        }

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("📞 Iniciando TelegramCallService...");
            await Task.CompletedTask;
        }
        
        public Task StopAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("📞 Deteniendo TelegramCallService...");
            return Task.CompletedTask;
        }

        // 🔴 EL RESTO DE MÉTODOS IGUAL (GetUserInfo, GetTelegramUserId, OnTelegramUpdates)
        // pero sin la autenticación duplicada
        
        private async Task<(long id, long accessHash)> GetUserInfo(long telegramUserId)
        {
            try
            {
                if (_client == null)
                {
                    _logger.LogError("❌ Cliente no inicializado");
                    return (0, 0);
                }

                _logger.LogDebug("🔍 Buscando usuario por ID {telegramUserId}", telegramUserId);

                var dialogs = await _client.Messages_GetAllDialogs();

                foreach (var user in dialogs.users.Values)
                {
                    if (user.id == telegramUserId)
                    {
                        return (user.id, user.access_hash);
                    }
                }

                _logger.LogWarning("⚠️ Usuario {telegramUserId} no encontrado en contactos", telegramUserId);
                return (0, 0);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error obteniendo información del usuario");
                return (0, 0);
            }
        }

        private async Task<long?> GetTelegramUserId(int userId)
        {
            try
            {
                using var conn = _db.GetConnection();
                await conn.OpenAsync();

                string sql = "SELECT telegram_chat_id FROM users WHERE id = @userId";
                using var cmd = new MySqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@userId", userId);

                var result = await cmd.ExecuteScalarAsync();

                if (result == null || result == DBNull.Value)
                    return null;

                return Convert.ToInt64(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error obteniendo telegram_chat_id para usuario {userId}", userId);
                return null;
            }
        }

        private Task OnTelegramUpdates(UpdatesBase updates)
        {
            try
            {
                foreach (var update in updates.UpdateList)
                {
                    if (update is UpdatePhoneCall phoneCallUpdate)
                    {
                        var call = phoneCallUpdate.phone_call;

                        switch (call)
                        {
                            case PhoneCallWaiting waiting:
                                _logger.LogDebug($"📞 Llamada {waiting.id} sigue sonando...");
                                break;

                            case PhoneCall activeCall:
                                _logger.LogInformation($"✅ ¡Usuario contestó la llamada {activeCall.id}!");

                                if (_pendingCalls.TryGetValue(activeCall.id, out var tcs))
                                {
                                    tcs.TrySetResult(true);
                                }
                                break;

                            case PhoneCallDiscarded discarded:
                                _logger.LogInformation($"❌ Llamada {discarded.id} rechazada o terminada");

                                if (_pendingCalls.TryGetValue(discarded.id, out var tcsDiscarded))
                                {
                                    tcsDiscarded.TrySetResult(false);
                                }
                                break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error procesando updates de Telegram");
            }

            return Task.CompletedTask;
        }

        // 🔴 ELIMINAR EnsureAuthenticatedAsync, GetUserClient, WaitForAuthenticationAsync
        // Ya no son necesarios porque todo lo maneja ITelegramClientManager
    }
}