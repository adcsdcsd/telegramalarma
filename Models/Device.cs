namespace MqttBrokerSegurityPonciano.Models
{
    public class Device
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public string Site { get; set; } = string.Empty;
        public string Place { get; set; } = string.Empty;
        public bool IsActive { get; set; }
    }
}