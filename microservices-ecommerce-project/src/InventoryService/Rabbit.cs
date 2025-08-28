using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text;
using System.Text.Json;

namespace InventoryService;

public class Bus {
    private readonly IConnection _conn;
    private readonly IModel _ch;
    public IModel Channel => _ch;
    public Bus(string uri) {
        var cf = new ConnectionFactory { Uri = new Uri(uri) };
        _conn = cf.CreateConnection();
        _ch = _conn.CreateModel();
        _ch.ExchangeDeclare("events", ExchangeType.Topic, durable: true);
    }
    public void Publish(string key, object message) {
        var body = JsonSerializer.SerializeToUtf8Bytes(message);
        var props = _ch.CreateBasicProperties(); props.ContentType = "application/json"; props.DeliveryMode = 2;
        _ch.BasicPublish("events", key, props, body);
    }
}
