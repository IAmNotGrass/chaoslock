using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;

namespace ChaosServer;

/// <summary>Source RCON client, used to ask the local server for its status (and SDR address).</summary>
sealed class Rcon : IDisposable {
	private const int Auth = 3, AuthResponse = 2, ExecCommand = 2, ResponseValue = 0;

	private readonly TcpClient _tcp;
	private readonly NetworkStream _stream;
	private int _nextId = 1;

	private Rcon(TcpClient tcp) {
		_tcp = tcp;
		_stream = tcp.GetStream();
		_stream.ReadTimeout = 5000;
	}

	public static async Task<Rcon> Connect(int port, string password) {
		var tcp = new TcpClient();
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
		await tcp.ConnectAsync("127.0.0.1", port, cts.Token);
		var rcon = new Rcon(tcp);
		int id = rcon.Send(Auth, password);
		// The server answers an empty RESPONSE_VALUE first, then AUTH_RESPONSE (id -1 on failure).
		for (int i = 0; i < 2; i++) {
			var (rid, type, _) = rcon.Read();
			if (type != AuthResponse) continue;
			if (rid == -1) throw new Exception("RCON 密码被拒绝");
			if (rid == id) return rcon;
		}
		throw new Exception("RCON 认证无响应");
	}

	public string Execute(string command) {
		Send(ExecCommand, command);
		// Mark the end of a possibly multi-packet answer with an empty request.
		int marker = Send(ResponseValue, "");
		var sb = new StringBuilder();
		while (true) {
			var (rid, _, body) = Read();
			if (rid == marker) break;
			sb.Append(body);
		}
		return sb.ToString();
	}

	private int Send(int type, string body) {
		int id = _nextId++;
		var payload = Encoding.UTF8.GetBytes(body);
		var packet = new byte[4 + 4 + 4 + payload.Length + 2];
		BinaryPrimitives.WriteInt32LittleEndian(packet, packet.Length - 4);
		BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(4), id);
		BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(8), type);
		payload.CopyTo(packet, 12);
		_stream.Write(packet);
		return id;
	}

	private (int Id, int Type, string Body) Read() {
		var head = new byte[4];
		_stream.ReadExactly(head);
		int size = BinaryPrimitives.ReadInt32LittleEndian(head);
		var rest = new byte[size];
		_stream.ReadExactly(rest);
		int id = BinaryPrimitives.ReadInt32LittleEndian(rest);
		int type = BinaryPrimitives.ReadInt32LittleEndian(rest.AsSpan(4));
		var body = Encoding.UTF8.GetString(rest, 8, Math.Max(0, size - 10));
		return (id, type, body);
	}

	public void Dispose() {
		_stream.Dispose();
		_tcp.Dispose();
	}
}
