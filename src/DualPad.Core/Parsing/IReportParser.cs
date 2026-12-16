using DualPad.Core.Devices;
using DualPad.Core.Models;

namespace DualPad.Core.Parsing;

public interface IReportParser
{
    bool Parse(ReadOnlySpan<byte> report, ConnectionType connection, ControllerState target);
}
