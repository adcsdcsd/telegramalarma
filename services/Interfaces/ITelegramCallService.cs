namespace MqttBrokerSegurityPonciano.Services.Interfaces
{
    /// <summary>
    /// Servicio para realizar llamadas de Telegram (hacer sonar el teléfono)
    /// </summary>
    public interface ITelegramCallService
    {
        /// <summary>
        /// Hace sonar el teléfono de un usuario de Telegram (llamada entrante)
        /// </summary>
        /// <param name="userId">ID del usuario en tu sistema (no el de Telegram)</param>
        /// <param name="lugar">Lugar donde ocurrió la alerta (para mensaje)</param>
        /// <returns>True si la llamada se inició correctamente</returns>
        Task<bool> MakePhoneRingAsync(int userId, string lugar);
        
        /// <summary>
        /// Verifica si el servicio está autenticado y listo
        /// </summary>
        bool IsAuthenticated { get; }
    }
}