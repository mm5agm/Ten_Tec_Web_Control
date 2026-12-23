# The Pegasus (Model 550)

## A radio with no front panel

The Pegasus has no display or knobs: a computer program is its front panel. It keeps nothing when switched off, so after every restart it must be told the frequency, mode, filter and every level again. TTWC does this for you, at connect and whenever the radio restarts by itself.

## The 302 keypad and knob

The optional Model 302 plugs into the radio. Turning its knob tunes the radio by the step set in TTWC, and the page follows. On its keypad, type a frequency in MHz and press ENT; F1 changes the step and F2 the mode (AM, USB, LSB, CW, FM in turn). What you type shows at the bottom of the page until you press ENT.

The keypad on the Front panel view works the same way.

## Serial connection

The radio's settings are fixed and TTWC uses them: 57600 baud, 8 data bits, no parity, 1 stop bit, RTS/CTS hardware flow control.

## Receive only

At stage 1 TTWC never sends a command that could make the radio transmit, and when it connects it tells the radio its transmitter is off.

## Not yet tried on a real radio

Everything here follows the Ten-Tec Pegasus Programmer's Guide and a Pegasus owner's own program, and has been tested against TTWC's simulated radio. Please report what you find on a real radio in [Discussions](https://github.com/mm5agm/Ten_Tec_Web_Control/discussions).
