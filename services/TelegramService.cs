using System;
using System.Threading;
using System.Threading.Tasks;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using MqttBrokerSegurityPonciano.Services.Interfaces; 
using MqttBrokerSegurityPonciano.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using TL;
using WTelegram;

// 👇 ALIAS para resolver conflicto de nombres
using BotUpdate = Telegram.Bot.Types.Update;
using TLUpdate = TL.Update;

namespace MqttBrokerSegurityPonciano.Services
{
    public class TelegramService : IHostedService, ITelegramService
    {
        private readonly string _botToken;
        private TelegramBotClient? _botClient;
        private readonly TelegramUserService _telegramUserService;
        private readonly TelegramDeviceService _deviceService;
        private readonly ILogger<TelegramService> _logger;
        private readonly IConfiguration _configuration;
        private readonly DatabaseService _db;
        private readonly ITelegramClientManager _clientManager;  // 👈 CAMBIADO: ahora usa el manager
        private CancellationTokenSource? _cts;
        
        private readonly long _myUserId;

        public TelegramService(
            DatabaseService db,
            MqttService mqttService,
            UserAccessService userAccess,
            IConfiguration configuration,
            ILogger<TelegramService> logger,
            ILogger<TelegramDeviceService> deviceLogger,
            ILogger<TelegramUserService> userLogger,
            ITelegramClientManager clientManager)  // 👈 CAMBIADO: inyectamos ITelegramClientManager
        {
            _botToken = configuration["Telegram:BotToken"] 
                ?? throw new InvalidOperationException("❌ Telegram:BotToken no configurado");
            
            _logger = logger;
            _configuration = configuration;
            _db = db;
            
            // 👇 Guardar referencia al clientManager (ya no a TelegramCallService)
            _clientManager = clientManager;
            
            _myUserId = configuration.GetValue<long>("Telegram:MyUserId");
            
            _telegramUserService = new TelegramUserService(db, userLogger);
            _deviceService = new TelegramDeviceService(db, mqttService, deviceLogger);
            
            // Iniciar espera de autenticación sin bloquear
            _ = EsperarAutenticacionInicial();
        }

        // 🔴 NUEVO: Método para esperar autenticación sin bloquear (ahora usa el manager)
        private async Task EsperarAutenticacionInicial()
        {
            try
            {
                _logger.LogInformation("⏳ Esperando autenticación de TelegramClientManager...");
                
                // Esperar a que el manager tenga el cliente autenticado
                int intentos = 0;
                while (!_clientManager.IsAuthenticated && intentos < 60) // 60 segundos máximo
                {
                    await Task.Delay(1000);
                    intentos++;
                    
                    if (intentos % 10 == 0)
                        _logger.LogInformation("⏳ Esperando autenticación... {intentos}/60 segundos", intentos);
                }
                
                if (_clientManager.IsAuthenticated)
                {
                    _logger.LogInformation("✅ TelegramClientManager ya está autenticado");
                }
                else
                {
                    _logger.LogWarning("⚠️ Tiempo de espera agotado para autenticación");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error esperando autenticación");
            }
        }

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("🤖 Iniciando Telegram Bot Service...");

            _botClient = new TelegramBotClient(_botToken);

            _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            var receiverOptions = new ReceiverOptions
            {
                AllowedUpdates = Array.Empty<UpdateType>()
            };

            _botClient.StartReceiving(
                updateHandler: HandleUpdateAsync,
                errorHandler: HandlePollingErrorAsync,
                receiverOptions: receiverOptions,
                cancellationToken: _cts.Token
            );

            _logger.LogInformation("✅ Bot de Telegram iniciado");
        }

        public async Task StopAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("🛑 Deteniendo Telegram Bot Service...");
            
            if (_cts != null)
            {
                await _cts.CancelAsync();
                _cts.Dispose();
            }
        }

        // 👇 NUEVO: Método para obtener el cliente SIEMPRE actualizado desde el manager
        private async Task<Client?> ObtenerClienteActualAsync()
        {
            try
            {
                // El manager ya maneja la espera y autenticación
                var cliente = await _clientManager.GetClientAsync();
                
                if (cliente?.User != null)
                {
                    _logger.LogDebug("✅ Cliente obtenido: {userName}", cliente.User.first_name ?? "Usuario");
                }
                
                return cliente;
            }
            catch (TimeoutException)
            {
                _logger.LogError("⏰ Tiempo de espera agotado (60s) obteniendo cliente");
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error obteniendo cliente");
                return null;
            }
        }

        // 📝 MÉTODO PARA ENVIAR MENSAJE COMO USUARIO
        public async Task SendMessageAsUserAsync(long chatId, string message)
        {
            try
            {
                _logger.LogInformation("🔍 ===== INTENTANDO ENVÍO COMO USUARIO =====");
                _logger.LogInformation("   📱 ChatId: {chatId}", chatId);
                
                // 🔴 OBTENER CLIENTE DEL MANAGER (ESPERA SI ES NECESARIO)
                var clienteActual = await ObtenerClienteActualAsync();
                
                _logger.LogInformation("   🤖 ¿Cliente obtenido? {existe}", clienteActual != null);
                
                if (clienteActual?.User == null)
                {
                    _logger.LogWarning("⚠️ Cliente no disponible - USANDO BOT COMO FALLBACK");
                    await SendMessageAsync(chatId.ToString(), message);
                    return;
                }

                _logger.LogInformation("🔑 Buscando access_hash para {chatId}...", chatId);
                long accessHash = await ObtenerAccessHash(chatId, clienteActual);
                _logger.LogInformation("   🔑 AccessHash obtenido: {accessHash}", accessHash);
                
                if (accessHash == 0)
                {
                    _logger.LogWarning("⚠️ AccessHash no encontrado para {chatId} - USANDO BOT COMO FALLBACK", chatId);
                    _logger.LogInformation("   💡 Sugerencia: El usuario debe enviar un mensaje a tu cuenta personal primero");
                    await SendMessageAsync(chatId.ToString(), message);
                    return;
                }

                _logger.LogInformation("📤 Enviando mensaje por MTProto a {chatId}...", chatId);
                var inputUser = new InputPeerUser(chatId, accessHash);
                await clienteActual.SendMessageAsync(inputUser, message);
                
                // 🔴 LOG DE ÉXITO CLARO
                _logger.LogInformation("🎉🎉🎉 ===== ¡ÉXITO TOTAL! =====");
                _logger.LogInformation("🎉🎉🎉 Mensaje enviado COMO USUARIO a {chatId}", chatId);
                _logger.LogInformation("   📝 Contenido: {msg}", message.Length > 30 ? message.Substring(0,30) + "..." : message);
                _logger.LogInformation("   👤 Desde: {userName}", clienteActual.User?.first_name ?? "Usuario personal");
                _logger.LogInformation("🎉🎉🎉 =========================");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error en envío como usuario - USANDO BOT COMO FALLBACK");
                _logger.LogInformation("   💡 Detalle del error: {tipoError}", ex.GetType().Name);
                await SendMessageAsync(chatId.ToString(), message);
            }
        }

        // 🔍 MÉTODO PARA OBTENER ACCESS_HASH
        private async Task<long> ObtenerAccessHash(long userId, Client cliente)
        {
            try
            {
                if (cliente == null) return 0;
                
                var dialogs = await cliente.Messages_GetAllDialogs();
                
                foreach (var user in dialogs.users.Values)
                {
                    if (user.id == userId)
                    {
                        return user.access_hash;
                    }
                }
                
                return 0;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error obteniendo access_hash");
                return 0;
            }
        }

        // 📝 MÉTODO ORIGINAL DEL BOT (FALLBACK)
        public async Task SendMessageAsync(string chatId, string message, bool disableNotification = false)
        {
            try
            {
                _botClient ??= new TelegramBotClient(_botToken);
                
                await _botClient.SendMessage(
                    chatId: chatId, 
                    text: message,
                    parseMode: ParseMode.Markdown,
                    disableNotification: disableNotification
                );
                
                _logger.LogInformation("✅ Mensaje enviado a {chatId}", chatId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error enviando mensaje a {chatId}", chatId);
            }
        }

        // ==================== MANEJO DE COMANDOS DEL BOT ====================
        
        private async Task HandleUpdateAsync(ITelegramBotClient bot, BotUpdate update, CancellationToken cancellationToken)
        {
            if (update.Message is not { } message || message.Text is not { } messageText)
                return;

            var chatId = message.Chat.Id.ToString();
            var firstName = message.From?.FirstName ?? "Usuario";
            var username = message.From?.Username;

            _logger.LogInformation("💬 [{chatId}] @{username}: {command}", 
                chatId, username ?? "sin_username", messageText);

            string command = messageText.Split(' ')[0].ToLower().Split('@')[0];

            try
            {
                switch (command)
                {
                    case "/start":
                        await HandleStartCommand(chatId, firstName);
                        break;
                        
                    case "/estado":
                        await HandleStatusCommand(chatId);
                        break;
                        
                    case "/activar":
                    case "/on":
                        await HandleActivateCommand(chatId, true);
                        break;
                        
                    case "/desactivar":
                    case "/off":
                        await HandleActivateCommand(chatId, false);
                        break;
                        
                    case "/ayuda":
                    case "/help":
                        await HandleHelpCommand(chatId);
                        break;
                        
                    default:
                        await SendMessageAsync(chatId, "❓ Comando no reconocido. Usa /ayuda.");
                        break;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error procesando comando {command} de {chatId}", command, chatId);
                await SendMessageAsync(chatId, "❌ Ocurrió un error interno. Intenta de nuevo más tarde.");
            }
        }

        private Task HandlePollingErrorAsync(ITelegramBotClient bot, Exception exception, HandleErrorSource source, CancellationToken cancellationToken)
        {
            if (exception is ApiRequestException apiEx)
            {
                _logger.LogError(apiEx, "❌ Error de API Telegram (código {errorCode}) - Source: {source}", apiEx.ErrorCode, source);
            }
            else
            {
                _logger.LogError(exception, "❌ Error en polling de Telegram - Source: {source}", source);
            }
            
            return Task.CompletedTask;
        }

        private async Task HandleStartCommand(string chatId, string firstName)
        {
            var user = await _telegramUserService.GetUserByChatIdAsync(chatId);

            if (user == null)
            {
                await SendMessageAsync(chatId, "❌ No estás registrado. Contacta al administrador.");
                return;
            }

            string nombre = user.FullName ?? firstName;

            if (user.IsActive)
            {
                await SendMessageAsync(chatId, $"✅ Hola *{nombre}*! Ya estás registrado.", 
                    disableNotification: true);
            }
            else
            {
                await SendMessageAsync(chatId,
                    $"⛔ Hola *{nombre}*, tu cuenta está *inactiva*.\n" +
                    $"🆔 ID: `{user.Id}`\nContacta al administrador.");
            }
        }

        private async Task HandleStatusCommand(string chatId)
        {
            var user = await _telegramUserService.GetUserByChatIdAsync(chatId);

            if (user == null)
            {
                await SendMessageAsync(chatId, "❌ No estás registrado. Usa /start.");
                return;
            }

            string estadoUsuario = user.IsActive ? "✅ ACTIVA" : "❌ INACTIVA";
            string mensaje = $@"👋 Hola *{user.FullName ?? "Usuario"}*!
📊 *ESTADO:* {estadoUsuario}";

            if (user.IsActive)
            {
                var devices = await _deviceService.GetDevicesByUserIdAsync(user.Id);
                
                if (devices.Count == 0)
                {
                    mensaje += "\n\n❌ No tenés dispositivos asignados.";
                }
                else
                {
                    mensaje += "\n\n📟 *DISPOSITIVOS:*";
                    foreach (var d in devices)
                    {
                        string icono = d.IsActive ? "🔴" : "⚫";
                        string estado = d.IsActive ? "ACTIVO" : "INACTIVO";
                        mensaje += $"\n{icono} {d.Place}: `{estado}`";
                    }
                    mensaje += "\n\n🛡️ *Sistema activo*";
                }
            }
            else
            {
                mensaje += "\n\n⚠️ *Sistema inactivo*";
            }

            await SendMessageAsync(chatId, mensaje);
        }

        private async Task HandleActivateCommand(string chatId, bool activar)
        {
            var user = await _telegramUserService.GetUserByChatIdAsync(chatId);

            if (user == null)
            {
                await SendMessageAsync(chatId, "❌ No estás registrado. Usa /start.");
                return;
            }

            if (!user.IsActive)
            {
                await SendMessageAsync(chatId, "⛔ Cuenta inactiva. No podés usar este comando.");
                return;
            }

            var (affected, topic, payload) = await _deviceService.ActivateAllDevicesAsync(user.Id, activar);

            string accion = activar ? "ACTIVADO(S)" : "DESACTIVADO(S)";
            string emoji = activar ? "✅" : "🔴";
            
            if (affected > 0)
            {
                await SendMessageAsync(chatId, $"{emoji} {affected} dispositivo(s) {accion}");
            }
            else
            {
                await SendMessageAsync(chatId, "✅ Comando enviado (sin dispositivos)");
            }

            _logger.LogInformation("🔧 Usuario {userId} ejecutó {accion} ({affected} dispositivos)", 
                user.Id, accion, affected);
        }

        private async Task HandleHelpCommand(string chatId)
        {
            string help = @"
🤖 *COMANDOS DISPONIBLES*

/start - Vincular tu cuenta
/estado - Ver estado del sistema
/activar - Activar TODOS los dispositivos
/desactivar - Desactivar TODOS los dispositivos
/ayuda - Mostrar esta ayuda

📝 Recordá que para recibir alertas, tu cuenta debe estar *ACTIVA*.";
            
            await SendMessageAsync(chatId, help);
        }
    }
}