# The Pegasus (Model 550)

## A radio with no front panel

The Pegasus has no display or knobs: a computer program is its front panel. It keeps nothing when switched off, so after every restart it must be told the frequency, mode, filter and every level again. TTWC does this for you, at connect and whenever the radio restarts by itself.

## The 302 keypad and knob

The optional Model 302 plugs into the radio. Turning its knob tunes the radio by the step set in TTWC, and the page follows. On its keypad, type a frequency in MHz and press ENT; F1 changes the step and F2 the mode (AM, USB, LSB, CW, FM in turn). What you type shows at the bottom of the page until you press ENT.

The keypad on the Front panel view works the same way.

## Serial connection

The radio's settings are fixed and TTWC uses them: 57600 baud, 8 data bits, no parity, 1 stop bit, RTS/CTS hardware flow control.

## Transmit

When TTWC connects it tells the radio its transmitter is off, and it refuses to send any transmit command until you press **Unlock transmit**. After that, a program on the CAT port can key the radio in USB or LSB, with audio from the ACCESSORY socket and a 2400 Hz transmit filter centred on 1500 Hz, which passes about 300 to 2700 Hz. The speech processor is off. See [Use WSJT-X](../how-to/wsjt-x.md).

## What has been tried on a real radio

TTWC follows the Ten-Tec Pegasus Programmer's Guide and a Pegasus owner's own program.

- **Tried on a real Pegasus**, by its owner, with an earlier version: receive in the Front panel, Modern and Mixed views, including the mode and filter buttons and the S-meter. All worked except RIT in the Mixed view.
- **Tested with the simulated radio only:** the RIT fixes made since then, the Standard view, VFO A and B, WSJT-X, and everything to do with transmit.

Please report what you find on a real radio in [Discussions](https://github.com/mm5agm/Ten_Tec_Web_Control/discussions).
