using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
    using MqttBrokerSegurityPonciano.Services;
namespace MqttBrokerSegurityPonciano.Controllers
{
    [ApiController]
    [Route("api/miniapp")]
    public class MiniAppController : ControllerBase
    {
        private readonly MiniAppAuthService _authService;
        private readonly TelegramUserService _userService;
        private readonly TelegramDeviceService _deviceService;

        public MiniAppController(
            MiniAppAuthService authService,
            TelegramUserService userService,
            TelegramDeviceService deviceService)
        {
            _authService = authService;
            _userService = userService;
            _deviceService = deviceService;
        }

        /// <summary>
        /// Endpoint para obtener los dispositivos del usuario
        /// </summary>

    private static readonly Dictionary<string, StreamWriter> _clients = new();

        [HttpGet("eventos")]
        public async Task Eventos([FromQuery] string initData)
        {
            // 1. Validar usuario
            if (!_authService.ValidateInitData(initData))
            {
                Response.StatusCode = 401;
                return;
            }

            var tgUser = _authService.GetUserFromInitData(initData);
            if (tgUser == null)
            {
                Response.StatusCode = 400;
                return;
            }

            var user = await _userService.GetUserByChatIdAsync(tgUser.id.ToString());
            var guest = await _userService.GetGuestByChatIdAsync(tgUser.id.ToString());
            
            if (user == null && guest == null)
            {
                Response.StatusCode = 404;
                return;
            }

            // 2. Configurar SSE
            Response.Headers.Append("Content-Type", "text/event-stream");
            Response.Headers.Append("Cache-Control", "no-cache");
            Response.Headers.Append("Connection", "keep-alive");

            var clientId = Guid.NewGuid().ToString();
            var writer = new StreamWriter(Response.Body);
            _clients[clientId] = writer;

            // Enviar heartbeat cada 30 segundos
            var heartbeat = Task.Run(async () =>
            {
                while (!Response.HttpContext.RequestAborted.IsCancellationRequested)
                {
                    await Task.Delay(30000);
                    try
                    {
                        await writer.WriteAsync($"event: heartbeat\ndata: {DateTime.Now.Ticks}\n\n");
                        await writer.FlushAsync();
                    }
                    catch
                    {
                        break;
                    }
                }
            });

            try
            {
                // Mantener conexión abierta
                while (!Response.HttpContext.RequestAborted.IsCancellationRequested)
                {
                    await Task.Delay(1000);
                }
            }
            finally
            {
                _clients.Remove(clientId);
                await writer.DisposeAsync();
            }
        }

        // Método estático para notificar cambios (lo llamaremos desde MqttService)
        public static async Task NotificarCambio(int deviceId, string lugar, bool activo)
        {
Console.WriteLine($"🔥 NOTIFICANDO - deviceId:{deviceId}, lugar:{lugar}, activo:{activo}");
    Console.WriteLine($"🔥 Clients conectados: {_clients.Count}");
                var mensaje = JsonSerializer.Serialize(new
            {
                deviceId = deviceId, 
                lugar = lugar,
                activo = activo,
                timestamp = DateTime.Now
            });

            var clientsToRemove = new List<string>();
            
            foreach (var client in _clients)
            {
                try
                {
                    await client.Value.WriteAsync($"event: cambio\ndata: {mensaje}\n\n");
                    await client.Value.FlushAsync();
                }
                catch
                {
                    clientsToRemove.Add(client.Key);
                }
            }

            foreach (var clientId in clientsToRemove)
            {
                _clients.Remove(clientId);
            }
        }
    





        [HttpGet("dispositivos")]
public async Task<IActionResult> GetDispositivos([FromQuery] string initData)
{
    // 1. Validar datos
    if (!_authService.ValidateInitData(initData))
        return Unauthorized(new { error = "Datos inválidos" });

    // 2. Obtener el usuario de Telegram
    var tgUser = _authService.GetUserFromInitData(initData);
    if (tgUser == null)
        return BadRequest(new { error = "Usuario no encontrado" });

    // 3. Buscar PRIMERO como usuario normal
    var user = await _userService.GetUserByChatIdAsync(tgUser.id.ToString());
    
    if (user != null)
    {
        // Es usuario real → validar si está activo
        if (!user.IsActive)
            return StatusCode(403, new { error = "Usuario inactivo" });

        var devices = await _deviceService.GetDevicesByUserIdAsync(user.Id);

        return Ok(new
        {
            user = new
            {
                nombre = user.FullName ?? tgUser.first_name,
                id = user.Id,
                esInvitado = false,
                puedeControlar = true
            },
            dispositivos = devices.Select(d => new
            {
                id = d.Id,
                site = d.Site,
                lugar = d.Place,
                activo = d.IsActive
            })
        });
    }

    // 4. Si no es usuario, buscar como INVITADO
    var guest = await _userService.GetGuestByChatIdAsync(tgUser.id.ToString());
    
    if (guest != null)
    {
        // Es invitado → obtener dueño
        var owner = await _userService.GetUserByIdAsync(guest.OwnerUserId);
        if (owner == null || !owner.IsActive)
            return StatusCode(403, new { error = "El dueño está inactivo" });

        var devices = await _deviceService.GetDevicesByUserIdAsync(owner.Id);

        return Ok(new
        {
            user = new
            {
                nombre = $"{guest.Name} (Invitado de {owner.FullName ?? "usuario"})",
                id = owner.Id,
                esInvitado = true,
                puedeControlar = guest.CanControl
            },
            dispositivos = devices.Select(d => new
            {
                id = d.Id,
                site = d.Site,
                lugar = d.Place,
                activo = d.IsActive
            })
        });
    }

    // 5. Si no está en ninguna tabla
    return NotFound(new { error = "Usuario no registrado" });
}

        [HttpPost("control/individual")]
public async Task<IActionResult> ControlIndividual([FromQuery] string initData, [FromBody] ControlIndividualRequest request)
{
    // 1. Validar datos
    if (!_authService.ValidateInitData(initData))
        return Unauthorized(new { error = "No autorizado" });

    var tgUser = _authService.GetUserFromInitData(initData);
    if (tgUser == null)
        return BadRequest(new { error = "Usuario no válido" });

    // 2. Buscar usuario en BD
    var user = await _userService.GetUserByChatIdAsync(tgUser.id.ToString());
    if (user == null || !user.IsActive)
        return NotFound(new { error = "Usuario no activo" });

    // 3. Ejecutar comando individual
    var (affected, topic, payload) = await _deviceService.ActivateSingleDeviceAsync(
        request.DeviceId, 
        user.Id, 
        request.Activar
    );

    return Ok(new 
    { 
        success = true, 
        message = $"Dispositivo {(request.Activar ? "activado" : "desactivado")}",
        affected 
    });
}

// Clase para el request
public class ControlIndividualRequest
{
    public int DeviceId { get; set; }
    public bool Activar { get; set; }
}

        /// <summary>
        /// Endpoint para activar/desactivar TODOS los dispositivos
        /// </summary>
        [HttpPost("control/todos")]
        public async Task<IActionResult> ControlTodos([FromQuery] string initData, [FromBody] ControlRequest request)
        {
            // 1. Validar datos
            if (!_authService.ValidateInitData(initData))
                return Unauthorized();

            var tgUser = _authService.GetUserFromInitData(initData);
            if (tgUser == null)
                return BadRequest();

            // 2. Buscar usuario en BD
            var user = await _userService.GetUserByChatIdAsync(tgUser.id.ToString());
            if (user == null || !user.IsActive)
                return NotFound();

            // 3. Ejecutar comando
            var (affected, topics, payload) = await _deviceService.ActivateAllDevicesAsync(
                 user.Id,
                 request.Activar
                );

            return Ok(new
            {
                success = true,
                affected,
                comando = payload
            });
        }

        public class ControlRequest
        {
            public bool Activar { get; set; }
        }
    }
}