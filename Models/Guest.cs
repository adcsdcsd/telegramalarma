namespace MqttBrokerSegurityPonciano.Models
{
    public class Guest
    {
        public long TelegramChatId { get; set; }
        public int OwnerUserId { get; set; }
        public string Name { get; set; } = string.Empty;
        public bool CanControl { get; set; }
        public bool CanReceiveAlerts { get; set; }
    }
}