# Controls

These work the same in every view. Where a view shows a control differently, [The views](views.md) says how.

## Top of the page

| Control | What it does |
|---------|--------------|
| **View** | Standard, Front panel, Modern or Mixed |
| **Display** | LCD colour, in every view but Modern |
| **Manual** | Opens this manual, from your own PC |
| Port list | The serial ports on this PC, and **SIM** for the simulated radio. Click it to refresh the list |
| **Connect** / **Disconnect** | Start or stop talking to the radio. TTWC remembers the port |
| Status | What the connection is doing; see [Quick start](../getting-started/quick-start.md) |

## Transmit strip

Under the top of the page, in every view. How to use it: [Use WSJT-X](../how-to/wsjt-x.md).

| Control | What it does |
|---------|--------------|
| **Unlock transmit** / **Lock transmit** | Lets a program on the CAT port key the radio, or stops it. Always locked when TTWC starts |
| **STOP** | Stops transmitting now, and locks transmit |
| State | Locked, ready and on which frequency, why it can't transmit here, or transmitting with the time and power |
| **Power** | The radio's own power setting in per cent, not watts |
| **Audio in** | Level of the audio from the ACCESSORY socket, 0 to 15 |
| WSJT-X port | The port number and how many programs are connected |
| **Allow programs on other PCs** | Off: only programs on the PC running TTWC can use the port |

## Frequency

- **Type it.** Click the frequency, type, press **Enter** (**Esc** cancels). `14.074`, `14.074.000` and `14,074` are read as MHz; `14074` as kHz; `14074000` as Hz.
- **Mouse wheel over a digit** of the frequency changes that digit: over the kHz digit it tunes 1 kHz a notch, over the 100 Hz digit 100 Hz a notch, and so on.
- **Mouse wheel** elsewhere on the display: one step per notch.
- **‹ ›** buttons, the tuning knob or the keypad: see [The views](views.md).
- The Pegasus covers 100 kHz to 30 MHz.

## VFO A and B

In the Standard view, **A** and **B** are two frequencies you can switch between, each with its own mode and filter. The one in use is lit. **Copy A to B** copies the one in use to the other; when B is in use the button says **Copy B to A**.

The Pegasus has one receiver and no VFOs of its own, so TTWC keeps both and retunes the receiver. You hear one at a time. Volume, gains, step and RIT are shared by both. TTWC remembers both between runs.

The other views work on whichever VFO is in use, and the LCD says which it is.

## Step

10 Hz, 50 Hz, 100 Hz, 500 Hz, 1 kHz, 2.5 kHz, 5 kHz and 10 kHz. The step is kept by TTWC; the radio doesn't need it.

## RIT

RIT moves the frequency you hear without moving the frequency on the display. Use it when a station is a little off your frequency.

- **RIT** turns it on and off. The offset is kept while it is off. Changing the offset switches RIT on.
- **− / +** change the offset by 10 Hz, and so does the mouse wheel over that row. It goes up to 9.99 kHz each way.
- **Clear** sets it back to zero.

The Pegasus has no RIT of its own, so TTWC does it by retuning the receiver. Changing band or recalling a memory leaves RIT as it was.

## Mode

LSB, USB, CW, AM and FM. Changing mode picks that mode's usual filter: 2.4 kHz for SSB, 525 Hz for CW, 6 kHz for AM, 8 kHz for FM.

## Filter

Any of the Pegasus's 34 receive filters: 300, 330, 375, 450, 525, 600, 675, 750, 900 Hz, then 1.05 to 3 kHz in 150 Hz steps, 3.3 to 6 kHz in 300 Hz steps, and 8 kHz.

## Band

160, 80, 60, 40, 30, 20, 17, 15, 12 and 10 m. A band button takes you back to where you last were on that band: frequency, mode and filter. The first time, it goes to a set frequency (for example 40 m: 7.100 MHz LSB). The button for the band you are in is lit. TTWC remembers these between runs.

## S-meter

Every view has an S-meter dial: S1 to S9, then +20, +40 and +60 dB in red. The small red mark holds the strongest signal for a second or two. Every view but Modern draws it in the display colour. The bar or segments under the frequency, in the other three views, show the same reading.

## Memories

The Pegasus has no memories of its own, so TTWC keeps them, up to 100.

- **+ Save current** saves the frequency, mode and filter. Give it a name, or leave the name blank to use the frequency.
- Click a memory to go to it. The memory you are on is outlined.
- **✎** renames it; **×** deletes it.

Memories are kept on the PC running TTWC, so every browser and tablet sees the same list.

## Levels

| Control | Range | Notes |
|---------|-------|-------|
| Volume (AF gain) | 0 to 100% | 0 is silent. *From the next version the sound comes in near the bottom of the slider; before, nothing was heard until nearly 30%. The same setting is louder than it was, so start low* |
| RF gain | 0 to 100% | |
| Squelch | off, S1 to S19 | Mutes the audio below this signal level |
| Noise blanker | off, 1 to 7 | |

## AGC and DSP

| Control | What it does |
|---------|--------------|
| **AGC** | Slow, Med or Fast |
| **NR** | Noise reduction. SSB and CW only |
| **Notch** | Automatic notch. SSB and CW only |
| **ATT** | Attenuator |

## Bottom of the page

- **302 keypad:** if you have a Model 302 keypad and knob on the radio, what you type on it shows here.
- **Messages:** what TTWC has done, newest first.
