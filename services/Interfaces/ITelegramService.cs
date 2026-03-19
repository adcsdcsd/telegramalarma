namespace MqttBrokerSegurityPonciano.Services.Interfaces
{
    /// <summary>
    /// Interfaz para el servicio de Telegram (envío de mensajes)
    /// </summary>
    public interface ITelegramService
    {
        /// <summary>
        /// Envía un mensaje a un chat de Telegram
        /// </summary>
        /// <param name="chatId">ID del chat (usuario o grupo)</param>
        /// <param name="message">Texto del mensaje</param>
        /// <param name="disableNotification">Si es true, el mensaje llega sin sonido</param>
        Task SendMessageAsync(string chatId, string message, bool disableNotification = false);
        Task SendMessageAsUserAsync(long chatId, string message);
    }
}