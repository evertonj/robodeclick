using ArduinoWebController.Models;
using ArduinoWebController.Services;
using Microsoft.AspNetCore.SignalR;

namespace ArduinoWebController.Hubs;

public sealed class ArduinoHub : Hub
{
    private readonly ArduinoSerialService _serialService;
    private readonly ArduinoCommandQueue _queue;
    private readonly MachineState _state;

    public ArduinoHub(ArduinoSerialService serialService, ArduinoCommandQueue queue, MachineState state)
    {
        _serialService = serialService;
        _queue = queue;
        _state = state;
    }

    public override async Task OnConnectedAsync()
    {
        await Clients.Caller.SendAsync("portsChanged", ArduinoSerialService.ListPorts());
        await Clients.Caller.SendAsync("stateChanged", _state.Snapshot());
        await base.OnConnectedAsync();
    }

    public Task<string[]> ListPorts() => Task.FromResult(ArduinoSerialService.ListPorts());

    public async Task Connect(string portName, int baudRate)
    {
        await _serialService.ConnectAsync(portName, baudRate);
        await Clients.All.SendAsync("portsChanged", ArduinoSerialService.ListPorts());
    }

    public async Task Disconnect()
    {
        await _queue.StopAndClearAsync("Fila limpa por desconexÃ£o.");
        await _serialService.DisconnectAsync();
        await Clients.All.SendAsync("portsChanged", ArduinoSerialService.ListPorts());
    }

    public Task SendCommand(string command) => EnqueueCommand(command);

    private async Task EnqueueCommand(string command, Func<Task>? onOk = null)
    {
        if (!_serialService.IsConnected)
        {
            throw new HubException("Conecte ao Arduino antes de enviar comandos.");
        }

        if (_queue.HasPendingWork)
        {
            throw new HubException("A fila estÃ¡ ocupada. Aguarde o comando atual terminar.");
        }

        await _queue.EnqueueAsync(command, onOk);
    }

    public Task Home() => EnqueueCommand("HOME", async () =>
    {
        _state.Zero();
        await Clients.All.SendAsync("stateChanged", _state.Snapshot());
    });

    public Task HomeX() => EnqueueCommand("HX", async () =>
    {
        var snapshot = _state.Snapshot();
        _state.SetCurrentPosition(0, snapshot.CurrentY);
        _state.SetTarget(0, snapshot.CurrentY);
        await Clients.All.SendAsync("stateChanged", _state.Snapshot());
    });

    public Task HomeY() => EnqueueCommand("HY", async () =>
    {
        var snapshot = _state.Snapshot();
        _state.SetCurrentPosition(snapshot.CurrentX, 0);
        _state.SetTarget(snapshot.CurrentX, 0);
        await Clients.All.SendAsync("stateChanged", _state.Snapshot());
    });

    public Task HomeZ() => SendCommand("HZ");

    public Task Sensors() => SendCommand("SEN");

    public Task ZUp() => SendCommand("ZU5");

    public Task ZDown() => SendCommand("ZD5");

    public async Task ZeroPosition()
    {
        if (_queue.HasPendingWork)
        {
            throw new HubException("Aguarde a fila terminar antes de zerar a posiÃ§Ã£o.");
        }

        _state.Zero();
        await Clients.All.SendAsync("stateChanged", _state.Snapshot());
        await Clients.All.SendAsync("log", new
        {
            timestamp = DateTimeOffset.Now.ToString("HH:mm:ss"),
            message = "PosiÃ§Ã£o atual zerada em X=0/Y=0"
        });
    }

    public async Task MoveTo(decimal targetX, decimal targetY)
    {
        if (!_serialService.IsConnected)
        {
            throw new HubException("Conecte ao Arduino antes de movimentar.");
        }

        await _queue.EnqueueMoveToAsync(targetX, targetY);
    }

    public async Task Jog(string direction, decimal widthMm, decimal heightMm)
    {
        if (!_serialService.IsConnected)
        {
            throw new HubException("Conecte ao Arduino antes de movimentar.");
        }

        if (widthMm <= 0 || heightMm <= 0)
        {
            throw new HubException("Informe largura e altura uteis maiores que zero.");
        }

        var snapshot = _state.Snapshot();
        var targetX = snapshot.CurrentX;
        var targetY = snapshot.CurrentY;

        switch (direction.Trim().ToUpperInvariant())
        {
            case "UP":
                targetY -= 1;
                break;
            case "DOWN":
                targetY += 1;
                break;
            case "LEFT":
                targetX += 1;
                break;
            case "RIGHT":
                targetX -= 1;
                break;
            default:
                throw new HubException("Direcao de jog invalida.");
        }

        await _queue.EnqueueMoveToAsync(targetX, targetY);
    }
}




