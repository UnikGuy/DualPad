using System.Collections.Concurrent;
using DualPad.Core.Devices;
using HidSharp;

namespace DualPad.Core.Hid;

public sealed class ControllerManager : IDisposable
{
    private readonly ConcurrentDictionary<string, ControllerDevice> _devices = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _scanLock = new();
    private bool _disposed;

    public event Action<ControllerDevice>? ControllerConnected;
    public event Action<ControllerDevice>? ControllerDisconnected;

    public IReadOnlyCollection<ControllerDevice> ConnectedControllers => _devices.Values.ToArray();

    public void Start()
    {
        DeviceList.Local.Changed += OnDeviceListChanged;
        ScanNow();
    }

    public void ScanNow()
    {
        if (_disposed)
        {
            return;
        }

        lock (_scanLock)
        {
            var hidDevices = DeviceList.Local.GetHidDevices().ToList();
            var presentPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var hid in hidDevices)
            {
                var type = KnownControllers.Identify(hid.VendorID, hid.ProductID);
                if (type == ControllerType.Unknown)
                {
                    continue;
                }

                // Skip auxiliary HID interfaces (e.g., audio/sensor-only sub-collections with tiny input reports)
                if (hid.GetMaxInputReportLength() < 10)
                {
                    continue;
                }

                presentPaths.Add(hid.DevicePath);

                if (_devices.ContainsKey(hid.DevicePath))
                {
                    continue;
                }

                var controller = new ControllerDevice(hid, type);
                controller.Disconnected += HandleControllerDisconnected;

                if (controller.Start())
                {
                    if (_devices.TryAdd(hid.DevicePath, controller))
                    {
                        ControllerConnected?.Invoke(controller);
                    }
                    else
                    {
                        controller.Dispose();
                    }
                }
                else
                {
                    controller.Dispose();
                }
            }

            // Clean up any controllers that are no longer enumerated
            foreach (var kvp in _devices.ToArray())
            {
                if (!presentPaths.Contains(kvp.Key))
                {
                    RemoveController(kvp.Key);
                }
            }
        }
    }

    private void OnDeviceListChanged(object? sender, DeviceListChangedEventArgs e)
    {
        Task.Run(ScanNow);
    }

    private void HandleControllerDisconnected(ControllerDevice device)
    {
        RemoveController(device.DevicePath);
    }

    private void RemoveController(string path)
    {
        if (_devices.TryRemove(path, out var removed))
        {
            removed.Disconnected -= HandleControllerDisconnected;
            removed.Dispose();
            ControllerDisconnected?.Invoke(removed);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DeviceList.Local.Changed -= OnDeviceListChanged;

        foreach (var kvp in _devices.ToArray())
        {
            if (_devices.TryRemove(kvp.Key, out var device))
            {
                device.Disconnected -= HandleControllerDisconnected;
                device.Dispose();
            }
        }
    }
}
