using MqttBrokerSegurityPonciano.Models;

namespace MqttBrokerSegurityPonciano.Services.Interfaces
{
    /// <summary>
    /// Interfaz para procesar mensajes MQTT
    /// </summary>
    public interface IMessageProcessor
    {
        /// <summary>
        /// Procesa un mensaje MQTT recibido
        /// </summary>
        /// <param name="message">Mensaje MQTT con toda la información</param>
        Task ProcessMessageAsync(Mqtttopic message);
        
    }
}