using TL;
using WTelegram;

namespace MqttBrokerSegurityPonciano.Services.Interfaces
{
    public interface ITelegramClientManager
    {
        Task<Client> GetClientAsync();
        bool IsAuthenticated { get; }
    }
}