using System.Globalization;
using System.Threading.Channels;
using ArduinoWebController.Hubs;
using ArduinoWebController.Models;
using Microsoft.AspNetCore.SignalR;

namespace ArduinoWebController.Services;

public sealed class ArduinoCommandQueue
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(120);
    private static readonly TimeSpan InterCommandDelay = TimeSpan.FromMilliseconds(300);
    private readonly ArduinoSerialService _serialService;
    private readonly MachineState _state;
    private readonly IHubContext<ArduinoHub> _hub;
    private readonly Channel<QueuedCommand> _channel = Channel.CreateUnbounded<QueuedCommand>();
    private readonly object _sync = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _worker;
    private int _queuedCount;

    public ArduinoCommandQueue(ArduinoSerialService serialService, MachineState state, IHubContext<ArduinoHub> hub)
    {
        _serialService = serialService;
        _state = state;
        _hub = hub;
        _worker = Task.Run(ProcessAsync);
    }

    public bool HasPendingWork
    {
        get
        {
            lock (_sync)
            {
                return _queuedCount > 0 || IsProcessing;
            }
        }
    }

    private bool IsProcessing { get; set; }

    public async Task EnqueueAsync(string command, Func<Task>? onOk = null)
    {
        var queued = new QueuedCommand(command, onOk);
        lock (_sync)
        {
            _queuedCount++;
        }

        await _channel.Writer.WriteAsync(queued);
        await BroadcastStateAsync();
    }

    public async Task EnqueueMoveToAsync(decimal targetX, decimal targetY)
    {
        var snapshot = _state.Snapshot();
        if (HasPendingWork)
        {
            throw new InvalidOperationException("A fila estÃ¡ ocupada. Aguarde o movimento atual terminar.");
        }

        targetX = Round(targetX);
        targetY = Round(targetY);
        var deltaX = Round(targetX - snapshot.CurrentX);
        var deltaY = Round(targetY - snapshot.CurrentY);

        if (deltaX == 0 && deltaY == 0)
        {
            _state.SetTarget(targetX, targetY);
            await BroadcastStateAsync();
            return;
        }

        _state.SetTarget(targetX, targetY);

        if (deltaX != 0 && deltaY != 0)
        {
            await EnqueueAsync($"XY{Format(deltaX)},{Format(deltaY)}", () =>
            {
                _state.SetCurrentPosition(targetX, targetY);
                return BroadcastStateAsync();
            });
            return;
        }

        if (deltaX > 0)
        {
            await EnqueueAsync($"XR{Format(deltaX)}", () =>
            {
                _state.SetCurrentPosition(targetX, _state.Snapshot().CurrentY);
                return BroadcastStateAsync();
            });
        }
        else if (deltaX < 0)
        {
            await EnqueueAsync($"XL{Format(Math.Abs(deltaX))}", () =>
            {
                _state.SetCurrentPosition(targetX, _state.Snapshot().CurrentY);
                return BroadcastStateAsync();
            });
        }

        if (deltaY > 0)
        {
            await EnqueueAsync($"YB{Format(deltaY)}", () =>
            {
                _state.SetCurrentPosition(_state.Snapshot().CurrentX, targetY);
                return BroadcastStateAsync();
            });
        }
        else if (deltaY < 0)
        {
            await EnqueueAsync($"YF{Format(Math.Abs(deltaY))}", () =>
            {
                _state.SetCurrentPosition(_state.Snapshot().CurrentX, targetY);
                return BroadcastStateAsync();
            });
        }
    }

    public async Task StopAndClearAsync(string reason)
    {
        while (_channel.Reader.TryRead(out _))
        {
            lock (_sync)
            {
                _queuedCount = Math.Max(0, _queuedCount - 1);
            }
        }

        _state.SetBusy(false, reason);
        await LogAsync(reason);
        await BroadcastStateAsync();
    }

    private async Task ProcessAsync()
    {
        await foreach (var item in _channel.Reader.ReadAllAsync(_cts.Token))
        {
            lock (_sync)
            {
                _queuedCount = Math.Max(0, _queuedCount - 1);
            }

            try
            {
                lock (_sync)
                {
                    IsProcessing = true;
                }

                _state.SetBusy(true, $"Executando {item.Command}");
                await BroadcastStateAsync();
                await _serialService.SendCommandAsync(item.Command, CommandTimeout, _cts.Token);

                if (item.OnOk is not null)
                {
                    await item.OnOk();
                }

                await Task.Delay(InterCommandDelay, _cts.Token);
            }
            catch (Exception ex)
            {
                await StopAndClearAsync($"Fila parada: {ex.Message}");
            }
            finally
            {
                bool stillBusy;
                lock (_sync)
                {
                    IsProcessing = false;
                    stillBusy = _queuedCount > 0;
                }

                _state.SetBusy(stillBusy, stillBusy ? "Aguardando prÃ³ximo comando" : "Pronto");
                await BroadcastStateAsync();
            }
        }
    }

    private static decimal Round(decimal value) => decimal.Round(value, 2);

    private static string Format(decimal value) =>
        Round(value).ToString("0.##", CultureInfo.InvariantCulture);

    private Task BroadcastStateAsync() => _hub.Clients.All.SendAsync("stateChanged", _state.Snapshot());

    private Task LogAsync(string message) => _hub.Clients.All.SendAsync("log", new
    {
        timestamp = DateTimeOffset.Now.ToString("HH:mm:ss"),
        message
    });

    private sealed record QueuedCommand(string Command, Func<Task>? OnOk);
}



