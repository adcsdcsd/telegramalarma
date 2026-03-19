using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using TL;
using WTelegram;
using MqttBrokerSegurityPonciano.Services.Interfaces;  // 👈 IMPORTANTE: usar la de Interfaces

namespace MqttBrokerSegurityPonciano.Services
{
    public class TelegramClientManager : ITelegramClientManager  // 👈 Implementa la interfaz
    {
        private readonly ILogger<TelegramClientManager> _logger;
        private readonly IConfiguration _configuration;
        private readonly SemaphoreSlim _authLock = new(1, 1);
        private Client? _client;
        private bool _isAuthenticated;
        private TaskCompletionSource<bool> _authTcs = new();

        public bool IsAuthenticated => _isAuthenticated;

        public TelegramClientManager(
            ILogger<TelegramClientManager> logger,
            IConfiguration configuration)
        {
            _logger = logger;
            _configuration = configuration;
            
            // Iniciar autenticación en background
            _ = Task.Run(AuthenticateAsync);
        }

        private async Task AuthenticateAsync()
        {
            await _authLock.WaitAsync();
            try
            {
                _logger.LogInformation("🔑 Iniciando autenticación del cliente Telegram...");

                int apiId = _configuration.GetValue<int>("Telegram:ApiId");
                string apiHash = _configuration["Telegram:ApiHash"] ?? "";
                string phoneNumber = _configuration["Telegram:PhoneNumber"] ?? "";

                if (apiId == 0 || string.IsNullOrEmpty(apiHash) || string.IsNullOrEmpty(phoneNumber))
                {
                    _logger.LogError("❌ Faltan credenciales de Telegram");
                    _authTcs.TrySetException(new InvalidOperationException("Credenciales no configuradas"));
                    return;
                }

                _client = new WTelegram.Client(what =>
                {
                    switch (what)
                    {
                        case "api_id": return apiId.ToString();
                        case "api_hash": return apiHash;
                        case "phone_number": return phoneNumber;
                        case "verification_code":
                            _logger.LogInformation("📞 Se necesita código de verificación");
                            Console.WriteLine("📱 Ingresa el código de Telegram: ");
                            return Console.ReadLine() ?? "";
                        default: return null;
                    }
                });

                _client.OnUpdates += OnTelegramUpdates;
                var user = await _client.LoginUserIfNeeded();

                _logger.LogInformation($"✅ Cliente autenticado como: {user.first_name} {user.last_name}");
                _isAuthenticated = true;
                _authTcs.TrySetResult(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error autenticando cliente");
                _authTcs.TrySetException(ex);
            }
            finally
            {
                _authLock.Release();
            }
        }

        private Task OnTelegramUpdates(UpdatesBase updates)
        {
            return Task.CompletedTask;
        }

        public async Task<Client> GetClientAsync()
        {
            try
            {
                await _authTcs.Task.WaitAsync(TimeSpan.FromSeconds(60));
                return _client!;
            }
            catch (TimeoutException)
            {
                _logger.LogError("⏰ Tiempo de espera agotado (60s)");
                throw;
            }
        }
    }
}