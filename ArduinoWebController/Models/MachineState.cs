namespace ArduinoWebController.Models;

public sealed class MachineState
{
    private readonly object _sync = new();

    public bool IsConnected { get; private set; }
    public bool IsBusy { get; private set; }
    public string? PortName { get; private set; }
    public int BaudRate { get; private set; } = 115200;
    public decimal CurrentX { get; private set; }
    public decimal CurrentY { get; private set; }
    public decimal? TargetX { get; private set; }
    public decimal? TargetY { get; private set; }
    public string LastStatus { get; private set; } = "Desconectado";

    public MachineStateSnapshot Snapshot()
    {
        lock (_sync)
        {
            return new MachineStateSnapshot(
                IsConnected,
                IsBusy,
                PortName,
                BaudRate,
                CurrentX,
                CurrentY,
                TargetX,
                TargetY,
                LastStatus);
        }
    }

    public void SetConnection(bool connected, string? portName, int baudRate)
    {
        lock (_sync)
        {
            IsConnected = connected;
            PortName = connected ? portName : null;
            BaudRate = baudRate;
            LastStatus = connected ? $"Conectado em {portName}" : "Desconectado";
            if (!connected)
            {
                IsBusy = false;
            }
        }
    }

    public void SetBusy(bool busy, string? status = null)
    {
        lock (_sync)
        {
            IsBusy = busy;
            if (!string.IsNullOrWhiteSpace(status))
            {
                LastStatus = status;
            }
        }
    }

    public void SetTarget(decimal x, decimal y)
    {
        lock (_sync)
        {
            TargetX = decimal.Round(x, 2);
            TargetY = decimal.Round(y, 2);
        }
    }

    public void SetCurrentPosition(decimal x, decimal y)
    {
        lock (_sync)
        {
            CurrentX = decimal.Round(x, 2);
            CurrentY = decimal.Round(y, 2);
        }
    }

    public void Zero()
    {
        lock (_sync)
        {
            CurrentX = 0;
            CurrentY = 0;
            TargetX = 0;
            TargetY = 0;
            LastStatus = "Posição zerada";
        }
    }
}

public sealed record MachineStateSnapshot(
    bool IsConnected,
    bool IsBusy,
    string? PortName,
    int BaudRate,
    decimal CurrentX,
    decimal CurrentY,
    decimal? TargetX,
    decimal? TargetY,
    string LastStatus);
