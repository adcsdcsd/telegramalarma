using TmaAuth; // Librería para validar Mini Apps
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;

namespace MqttBrokerSegurityPonciano.Services
{
    /// <summary>
    /// Servicio para autenticar las Mini Apps de Telegram
    /// </summary>
    public class MiniAppAuthService
    {
        private readonly string _botToken;
        private readonly DatabaseService _db;
        private readonly ILogger<MiniAppAuthService> _logger;
        private readonly IConfiguration _config;

        public MiniAppAuthService(
            DatabaseService db, 
            IConfiguration config,
            ILogger<MiniAppAuthService> logger) // 👈 Agregamos logger
        {
            _db = db;
            _config = config;
            _logger = logger;
            
            // 👇 Mejor: sin hardcode, solo configuración
            _botToken = config["Telegram:BotToken"] 
                ?? throw new InvalidOperationException("❌ Telegram:BotToken no está configurado");
        }

        /// <summary>
        /// Valida los datos que envía Telegram desde la Mini App
        /// </summary>
        public bool ValidateInitData(string initData)
        {
            try
            {
                if (string.IsNullOrEmpty(initData))
                {
                    _logger.LogWarning("⚠️ InitData vacío o nulo");
                    return false;
                }

                var validator = new TmaInitDataValidator();
                var isValid = validator.Validate(initData, _botToken, TimeSpan.FromHours(24));
                
                if (isValid)
                {
                    _logger.LogDebug("✅ InitData válido");
                }
                else
                {
                    _logger.LogWarning("⚠️ InitData inválido");
                }
                
                return isValid;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error validando InitData");
                return false;
            }
        }

        /// <summary>
        /// Obtiene el usuario de Telegram desde los datos
        /// </summary>
        public TelegramUser? GetUserFromInitData(string initData)
        {
            try
            {
                var parsed = ParseInitData(initData);
                
                if (!parsed.ContainsKey("user"))
                {
                    _logger.LogWarning("⚠️ No se encontró 'user' en InitData");
                    return null;
                }

                var userJson = parsed["user"];
                var user = JsonSerializer.Deserialize<TelegramUser>(userJson);
                
                if (user != null)
                {
                    _logger.LogDebug("✅ Usuario obtenido: {userId} - {firstName}", user.id, user.first_name);
                }
                
                return user;
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "❌ Error deserializando usuario");
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error obteniendo usuario de InitData");
                return null;
            }
        }

        /// <summary>
        /// Parsea el initData en un diccionario clave-valor
        /// </summary>
        private Dictionary<string, string> ParseInitData(string initData)
        {
            var dict = new Dictionary<string, string>();
            
            if (string.IsNullOrEmpty(initData))
                return dict;

            var pairs = initData.Split('&', StringSplitOptions.RemoveEmptyEntries);

            foreach (var pair in pairs)
            {
                var keyValue = pair.Split('=');
                if (keyValue.Length == 2)
                {
                    try
                    {
                        dict[keyValue[0]] = Uri.UnescapeDataString(keyValue[1]);
                    }
                    catch
                    {
                        // Si falla el unescape, guardamos el valor original
                        dict[keyValue[0]] = keyValue[1];
                    }
                }
            }
            
            _logger.LogDebug("📦 InitData parseado: {count} campos", dict.Count);
            return dict;
        }
    }

    /// <summary>
    /// Modelo del usuario de Telegram
    /// </summary>
    public class TelegramUser
    {
        public long id { get; set; }
        public string? first_name { get; set; }
        public string? last_name { get; set; }
        public string? username { get; set; }
        public string? language_code { get; set; }
        
        // 👇 Propiedad calculada útil
        public string FullName => $"{first_name} {last_name}".Trim();
    }
}