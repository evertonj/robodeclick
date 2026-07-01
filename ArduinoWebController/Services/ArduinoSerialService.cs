using System.IO.Ports;
using System.Text;
using ArduinoWebController.Hubs;
using ArduinoWebController.Models;
using Microsoft.AspNetCore.SignalR;

namespace ArduinoWebController.Services;

public sealed class ArduinoSerialService : IDisposable
{
    private readonly IHubContext<ArduinoHub> _hub;
    private readonly MachineState _state;
    private readonly object _sync = new();
    private readonly StringBuilder _receiveBuffer = new();
    private TaskCompletionSource<string>? _pendingResponse;
    private SerialPort? _serialPort;

    public ArduinoSerialService(IHubContext<ArduinoHub> hub, MachineState state)
    {
        _hub = hub;
        _state = state;
    }

    public bool IsConnected
    {
        get
        {
            lock (_sync)
            {
                return _serialPort?.IsOpen == true;
            }
        }
    }

    public static string[] ListPorts() => SerialPort.GetPortNames().OrderBy(x => x).ToArray();

    public async Task ConnectAsync(string portName, int baudRate)
    {
        if (string.IsNullOrWhiteSpace(portName))
        {
            throw new ArgumentException("Informe a porta serial.", nameof(portName));
        }

        lock (_sync)
        {
            if (_serialPort?.IsOpen == true)
            {
                throw new InvalidOperationException("A porta serial já está conectada.");
            }

            _serialPort = new SerialPort(portName, baudRate)
            {
                NewLine = "\n",
                ReadTimeout = 500,
                WriteTimeout = 500,
                Encoding = Encoding.ASCII,
                DtrEnable = true,
                RtsEnable = true
            };

            _serialPort.DataReceived += OnDataReceived;
            _serialPort.Open();
        }

        _state.SetConnection(true, portName, baudRate);
        await BroadcastStateAsync();
        await LogAsync($"Conectado: {portName} @ {baudRate}");
    }

    public async Task DisconnectAsync()
    {
        SerialPort? port;
        lock (_sync)
        {
            port = _serialPort;
            _serialPort = null;
            if (port is not null)
            {
                port.DataReceived -= OnDataReceived;
            }

            _pendingResponse?.TrySetCanceled();
            _pendingResponse = null;
        }

        if (port is not null)
        {
            if (port.IsOpen)
            {
                port.Close();
            }

            port.Dispose();
        }

        _state.SetConnection(false, null, 115200);
        await BroadcastStateAsync();
        await LogAsync("Desconectado");
    }

    public async Task<string> SendCommandAsync(string command, TimeSpan timeout, CancellationToken cancellationToken)
    {
        command = NormalizeCommand(command);
        TaskCompletionSource<string> responseSource;

        lock (_sync)
        {
            if (_serialPort?.IsOpen != true)
            {
                throw new InvalidOperationException("Arduino não conectado.");
            }

            if (_pendingResponse is not null)
            {
                throw new InvalidOperationException("Já existe um comando aguardando resposta.");
            }

            responseSource = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pendingResponse = responseSource;
            _serialPort.Write(command + "\n");
        }

        await _hub.Clients.All.SendAsync("commandSent", command, cancellationToken);
        await LogAsync($"Enviado: {command}");

        using var timeoutCts = new CancellationTokenSource(timeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        try
        {
            using (linkedCts.Token.Register(() => responseSource.TrySetCanceled(linkedCts.Token)))
            {
                var response = await responseSource.Task;
                if (!response.Equals("OK", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Arduino retornou erro: {response}");
                }

                return response;
            }
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested)
        {
            throw new TimeoutException($"Timeout aguardando OK para {command}.");
        }
        finally
        {
            lock (_sync)
            {
                if (ReferenceEquals(_pendingResponse, responseSource))
                {
                    _pendingResponse = null;
                }
            }
        }
    }

    private static string NormalizeCommand(string command)
    {
        command = command.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(command))
        {
            throw new ArgumentException("Comando vazio.", nameof(command));
        }

        return command;
    }

    private void OnDataReceived(object sender, SerialDataReceivedEventArgs e)
    {
        try
        {
            string chunk;
            lock (_sync)
            {
                if (_serialPort is null)
                {
                    return;
                }

                chunk = _serialPort.ReadExisting();
            }

            foreach (var line in ExtractLines(chunk))
            {
                _ = HandleLineAsync(line);
            }
        }
        catch (Exception ex)
        {
            _ = LogAsync($"Erro de leitura serial: {ex.Message}");
        }
    }

    private IEnumerable<string> ExtractLines(string chunk)
    {
        var completed = new List<string>();

        lock (_sync)
        {
            _receiveBuffer.Append(chunk);
            while (true)
            {
                var text = _receiveBuffer.ToString();
                var index = text.IndexOf('\n');
                if (index < 0)
                {
                    break;
                }

                var line = text[..index].Trim('\r', '\n', ' ');
                _receiveBuffer.Remove(0, index + 1);
                if (!string.IsNullOrWhiteSpace(line))
                {
                    completed.Add(line);
                }
            }
        }

        return completed;
    }

    private async Task HandleLineAsync(string line)
    {
        line = line.Trim();
        await _hub.Clients.All.SendAsync("responseReceived", line);
        await LogAsync($"Recebido: {line}");

        TaskCompletionSource<string>? pending;
        lock (_sync)
        {
            pending = _pendingResponse;
        }

        if (pending is null)
        {
            return;
        }

        if (line.Equals("OK", StringComparison.OrdinalIgnoreCase))
        {
            pending.TrySetResult(line);
            return;
        }

        if (line.Contains("ERRO", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("Fim de curso atingido", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("Comando desconhecido", StringComparison.OrdinalIgnoreCase))
        {
            pending.TrySetResult(line);
        }
    }

    private Task BroadcastStateAsync() => _hub.Clients.All.SendAsync("stateChanged", _state.Snapshot());

    private Task LogAsync(string message) => _hub.Clients.All.SendAsync("log", new
    {
        timestamp = DateTimeOffset.Now.ToString("HH:mm:ss"),
        message
    });

    public void Dispose()
    {
        if (_serialPort is not null)
        {
            _serialPort.DataReceived -= OnDataReceived;
            _serialPort.Dispose();
        }
    }
}
