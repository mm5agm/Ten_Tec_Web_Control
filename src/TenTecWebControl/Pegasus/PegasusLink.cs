using System.IO.Ports;
using System.Text;

namespace TenTecWebControl.Pegasus;

/// <summary>The byte link to the radio: the real serial port, or the simulator.</summary>
public interface IPegasusLink : IDisposable
{
    void Write(byte[] data);
    /// <summary>Returns what has arrived, waiting at most about 40 ms. Empty if nothing.</summary>
    byte[] Read();
}

public sealed class SerialPegasusLink : IPegasusLink
{
    readonly SerialPort _port;
    readonly byte[] _buffer = new byte[4096];

    public SerialPegasusLink(string portName)
    {
        // Fixed by the radio: 57600 baud, 8 data bits, no parity, 1 stop bit, RTS/CTS flow control (guide p3).
        _port = new SerialPort(portName, 57600, Parity.None, 8, StopBits.One)
        {
            Handshake = Handshake.RequestToSend,
            ReadTimeout = 40,
            WriteTimeout = 650,
        };
        _port.Open();
        _port.DiscardInBuffer();
    }

    public void Write(byte[] data) => _port.Write(data, 0, data.Length);

    public byte[] Read()
    {
        try
        {
            int n = _port.Read(_buffer, 0, Math.Clamp(_port.BytesToRead, 1, _buffer.Length));
            return _buffer[..n];
        }
        catch (TimeoutException)
        {
            return [];
        }
    }

    public void Dispose() => _port.Dispose();
}

/// <summary>
/// A pretend Pegasus for testing without the radio (port name "SIM").
/// It starts in SYSTEM/MONITOR mode, like a radio just switched on, and answers
/// XX, P1, ?V and ?S. Everything else it accepts silently, as the real radio does.
/// It "transmits" after #1 and Q1, and like the real one stops by itself when nothing
/// has been sent to it for 2.5 seconds.
/// </summary>
public sealed class SimulatedPegasusLink : IPegasusLink
{
    readonly object _gate = new();
    readonly Queue<byte> _out = new();
    readonly List<byte[]> _received = [];
    bool _radioMode;
    bool _enabled, _keyed;
    int _power;
    DateTime _lastCommand;
    readonly Random _rng = new();

    /// <summary>For tests: a radio that has gone silent, or that ignores the key.</summary>
    public bool Silent { get; set; }
    public bool RefusesToTransmit { get; set; }

    public bool Transmitting
    {
        get
        {
            lock (_gate)
            {
                if (DateTime.UtcNow - _lastCommand > TimeSpan.FromSeconds(2.5)) _keyed = false;
                return _radioMode && _enabled && _keyed && !RefusesToTransmit;
            }
        }
    }

    public IReadOnlyList<byte[]> Received { get { lock (_gate) return _received.ToList(); } }

    public void Write(byte[] data)
    {
        lock (_gate)
        {
            _received.Add(data);
            bool transmitting = Transmitting;       // before this command resets the keep-alive timer
            _lastCommand = DateTime.UtcNow;
            if (Silent) return;
            string s = Encoding.ASCII.GetString(data);
            if (s == "XX\r") Reply(_radioMode ? " RADIO START\r" : " DSP START\r");
            else if (!_radioMode && s == "P1\r") { _radioMode = true; Reply(" RADIO START\r"); }
            else if (_radioMode && s == "?V\r") Reply("VER 1201\r");
            else if (_radioMode && s is "#0\r" or "#1\r") _enabled = s[1] == '1';
            else if (_radioMode && s is "Q0\r" or "Q1\r") _keyed = s[1] == '1';
            else if (_radioMode && data.Length == 3 && data[0] == 'P') _power = data[1];
            else if (_radioMode && s == "?S\r" && transmitting)
                foreach (byte b in new byte[] { (byte)'T', (byte)(5 + _power * 95 / 255), (byte)(_power / 100), 0x0D }) _out.Enqueue(b);
            else if (_radioMode && s == "?S\r") Reply($"S{0x0300 + _rng.Next(0, 0x0400):X4}\r");
        }
    }

    /// <summary>Act as if the radio's power had been switched off and on.</summary>
    public void PowerCycle()
    {
        lock (_gate) { _radioMode = _enabled = _keyed = false; Reply(" DSP START\r"); }
    }

    /// <summary>Act as if the 302 knob had been turned.</summary>
    public void TurnKnob(short steps)
    {
        lock (_gate) foreach (byte b in new byte[] { (byte)'!', (byte)(steps >> 8), (byte)steps, 0, 0x0D }) _out.Enqueue(b);
    }

    void Reply(string s) { foreach (byte b in Encoding.ASCII.GetBytes(s)) _out.Enqueue(b); }

    public byte[] Read()
    {
        lock (_gate)
        {
            if (_out.Count > 0)
            {
                var r = _out.ToArray();
                _out.Clear();
                return r;
            }
        }
        Thread.Sleep(20);
        return [];
    }

    public void Dispose() { }
}
