using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Gta6Launcher.Services;

/// <summary>Leitura instantânea do eixo de direção e dos gatilhos (pedais) do volante.</summary>
public sealed record WheelInputReading(
    bool Connected,
    bool Calibrated,
    string DeviceLabel,
    string Backend,
    int RawAxis,
    double Normalized,
    double AngleDegrees,
    double CenterRaw,
    double MaxAngleDegrees,
    int RawBrake = 0,
    int RawThrottle = 0)
{
    public static WheelInputReading Disconnected(string reason = "XInput sem controle conectado") =>
        new(false, false, "Nenhum volante detectado", reason, 0, 0, 0, 0, WheelInputReader.MaxAngleDegrees);

    public double RangeDegrees => MaxAngleDegrees * 2.0;

    /// <summary>Freio (gatilho esquerdo, LT) em 0..100%.</summary>
    public int BrakePercent => (int)Math.Round(Math.Clamp(RawBrake, 0, 255) * 100.0 / 255.0);

    /// <summary>Acelerador (gatilho direito, RT) em 0..100%.</summary>
    public int ThrottlePercent => (int)Math.Round(Math.Clamp(RawThrottle, 0, 255) * 100.0 / 255.0);
}

/// <summary>
/// Lê o volante HORI Force pelo XInput (é assim que o HORI Racing Wheel Overdrive se apresenta
/// no Windows: controle Xbox, slot XInput, direção no eixo esquerdo LX e pedais nos gatilhos
/// LT = freio e RT = acelerador). A API winmm/joyGetPosEx usada antes não enxerga esse volante.
/// Joysticks legados continuam aceitos como alternativa (sem gatilhos).
///
/// O HORI entrega LX em passo fino e com uma pequena deriva de repouso (fica alternando alguns
/// poucos décimos por cento perto do centro). Por isso o leitor:
///   1. aplica um filtro de mediana de 3 amostras (remove picos isolados);
///   2. calibra o centro com amostras estáveis ao conectar (ou ao pedir recentralizar);
///   3. normaliza cada lado até o fim de curso real do XInput (-32768..32767);
///   4. converte o curso em graus e suaviza a agulha para os ~60 quadros por segundo da UI.
/// Os gatilhos são lidos crus (0..255) na mesma consulta, sem filtro nem calibração: servem só
/// para a telemetria da página Volante. Nenhum force feedback é comandado e nada é gravado no
/// jogo ou no mod.
/// </summary>
public sealed class WheelInputReader
{
    /// <summary>Curso máximo do HORI Racing Wheel Overdrive (270° no total, ±135°).</summary>
    public const double MaxAngleDegrees = 135.0;

    private const short XInputMin = short.MinValue; // -32768
    private const short XInputMax = short.MaxValue; //  32767
    private const int CalibrationFrames = 16;
    private const int CalibrationMaxSpread = 512;
    private const double FollowAlpha = 0.38;

    private readonly Queue<int> _median = new();
    private readonly List<int> _calibration = new();
    private bool _calibrated;
    private double _center;
    private double _displayNormalized;
    private int _xinputSlot = -1;
    private string _deviceLabel = "";
    private string _backend = "";

    /// <summary>Pede uma nova calibração de centro; a próxima leitura estável vira o novo zero.</summary>
    public void Recenter()
    {
        _calibrated = false;
        _calibration.Clear();
        _median.Clear();
        _displayNormalized = 0;
    }

    public WheelInputReading Poll()
    {
        string? legacyError = null;
        var raw = ReadXInput(out _);
        if (raw == null) raw = ReadLegacyJoystick(out legacyError);
        if (raw == null)
        {
            _median.Clear();
            _calibration.Clear();
            _calibrated = false;
            _displayNormalized = 0;
            return WheelInputReading.Disconnected(legacyError ?? "Conecte o HORI Force na USB");
        }

        // filtro de mediana: um pico isolado (ex.: leitura 0 no meio do curso) não move o volante
        _median.Enqueue(raw.Value.Raw);
        while (_median.Count > 3) _median.Dequeue();
        var ordered = _median.OrderBy(v => v).ToArray();
        var filtered = ordered[ordered.Length / 2];

        if (!_calibrated)
        {
            _calibration.Add(raw.Value.Raw);
            if (_calibration.Count >= CalibrationFrames)
            {
                var min = _calibration.Min();
                var max = _calibration.Max();
                if (max - min <= CalibrationMaxSpread)
                {
                    var sorted = _calibration.OrderBy(v => v).ToArray();
                    _center = sorted[sorted.Length / 2];
                    _calibrated = true;
                    _displayNormalized = Normalize(filtered, _center);
                }
                else
                {
                    // ainda em movimento (ou terminando de acomodar): desliza a janela até achar repouso
                    _calibration.RemoveAt(0);
                }
            }
        }

        double target = _calibrated ? Normalize(filtered, _center) : Normalize(filtered, 0);
        if (_calibrated)
            _displayNormalized += (target - _displayNormalized) * FollowAlpha;
        else
            _displayNormalized = target;

        var angle = Math.Clamp(_displayNormalized * MaxAngleDegrees, -MaxAngleDegrees, MaxAngleDegrees);
        return new WheelInputReading(
            true,
            _calibrated,
            raw.Value.Label,
            raw.Value.Backend,
            filtered,
            target,
            angle,
            _center,
            MaxAngleDegrees,
            raw.Value.Brake,
            raw.Value.Throttle);
    }

    /// <summary>
    /// Converte o eixo bruto em -1..+1 respeitando o centro calibrado. O XInput satura perto de
    /// -32768 e +32767; normalizar cada lado separadamente faz o batente físico chegar exatamente
    /// ao batente virtual (±MaxAngleDegrees) mesmo com a pequena deriva de repouso do sensor.
    /// </summary>
    public static double Normalize(double raw, double center)
    {
        var delta = raw - center;
        if (delta > 0)
        {
            var span = Math.Max(1.0, XInputMax - center);
            return Math.Clamp(delta / span, 0.0, 1.0);
        }
        if (delta < 0)
        {
            var span = Math.Max(1.0, center - XInputMin);
            return Math.Clamp(delta / span, -1.0, 0.0);
        }
        return 0.0;
    }

    private readonly record struct RawSample(int Raw, string Label, string Backend, int Brake = 0, int Throttle = 0);

    private RawSample? ReadXInput(out int slot)
    {
        // se o slot já estava ativo, testa primeiro; se desconectou, procura de novo nos 4 slots
        if (_xinputSlot >= 0 && TryXInput((uint)_xinputSlot, out var lx, out var brake, out var throttle, out _))
        {
            slot = _xinputSlot;
            return new RawSample(lx, _deviceLabel, "XInput", brake, throttle);
        }
        _xinputSlot = -1;
        for (uint i = 0; i < 4; i++)
        {
            if (!TryXInput(i, out var axis, out var trigBrake, out var trigThrottle, out _)) continue;
            if (_backend != "XInput")
            {
                _calibration.Clear();
                _calibrated = false;
            }
            _xinputSlot = (int)i;
            _backend = "XInput";
            _deviceLabel = IsHoriWheelPresent()
                ? $"HORI Force · XInput {i}"
                : $"Controle Xbox · XInput {i}";
            _median.Clear();
            _displayNormalized = 0;
            slot = _xinputSlot;
            return new RawSample(axis, _deviceLabel, _backend, trigBrake, trigThrottle);
        }
        slot = -1;
        return null;
    }

    private RawSample? ReadLegacyJoystick(out string? error)
    {
        error = null;
        try
        {
            for (uint id = 0; id < 16; id++)
            {
                var info = new JoyInfoEx { Size = (uint)Marshal.SizeOf<JoyInfoEx>(), Flags = 0xFF };
                if (JoyGetPosEx(id, ref info) != 0) continue;
                var signed = Math.Clamp((int)info.X - 32768, XInputMin, XInputMax);
                if (_backend != "Joystick")
                {
                    _median.Clear();
                    _calibration.Clear();
                    _calibrated = false;
                    _displayNormalized = 0;
                }
                _backend = "Joystick";
                _deviceLabel = $"Joystick do Windows · ID {id}";
                return new RawSample(signed, _deviceLabel, _backend);
            }
        }
        catch (Exception ex) { error = "Falha ao consultar joysticks: " + ex.Message; }
        return null;
    }

    private static bool TryXInput(uint slot, out short lx, out int brake, out int throttle, out uint packet)
    {
        lx = 0;
        brake = 0;
        throttle = 0;
        packet = 0;
        try
        {
            if (XInputGetState(slot, out var state) != 0) return false;
            lx = state.Gamepad.ThumbLX;
            brake = state.Gamepad.LeftTrigger;
            throttle = state.Gamepad.RightTrigger;
            packet = state.PacketNumber;
            return true;
        }
        catch (DllNotFoundException) { return false; }
        catch (EntryPointNotFoundException) { return false; }
    }

    /// <summary>Confere no registro se o volante HORI (VID 0F0D, PIDs do Racing Wheel Overdrive) está enumerado.</summary>
    private static bool IsHoriWheelPresent()
    {
        try
        {
            using var usb = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB");
            if (usb == null) return false;
            foreach (var name in usb.GetSubKeyNames())
                if (name.StartsWith("VID_0F0D&PID_0151", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("VID_0F0D&PID_0152", StringComparison.OrdinalIgnoreCase))
                    return true;
        }
        catch { /* detecção amigável é opcional */ }
        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputGamepad
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short ThumbLX;
        public short ThumbLY;
        public short ThumbRX;
        public short ThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint PacketNumber;
        public XInputGamepad Gamepad;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JoyInfoEx
    {
        public uint Size;
        public uint Flags;
        public uint X;
        public uint Y;
        public uint Z;
        public uint R;
        public uint U;
        public uint V;
        public uint Buttons;
        public uint ButtonNumber;
        public uint Pov;
        public uint Reserved1;
        public uint Reserved2;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState(uint dwUserIndex, out XInputState pState);

    [DllImport("winmm.dll", EntryPoint = "joyGetPosEx")]
    private static extern uint JoyGetPosEx(uint uJoyID, ref JoyInfoEx pji);
}
