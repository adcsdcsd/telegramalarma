using MySql.Data.MySqlClient;

namespace MqttBrokerSegurityPonciano.Services
{
    public class DatabaseService
    {
        private readonly string _connectionString;

        public DatabaseService()
        {
            _connectionString =
                "Server=127.0.0.1;" +
                "Database=segurity;" +
                "Uid=root;" +
                "Pwd=root;" +
                "Port=3306;";
        }

        public MySqlConnection GetConnection()
        {
            return new MySqlConnection(_connectionString);
        }
    }
}
