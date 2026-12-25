# What TTWC is

Ten-Tec Web Control (**TTWC**) is a web-based control panel for Ten-Tec radios. It runs as a small program on your shack PC and you use it from a web browser, on the same PC or on any device on your home network.

## Radios

| Model | Status |
|-------|--------|
| Pegasus (Model 550) | Receive, and transmit from WSJT-X. Receive has been tried on a real radio, with an earlier version; WSJT-X and transmit with the simulated radio only |
| Jupiter (Model 538) | Planned, later |

The Pegasus is a "black box" receiver and transmitter with no knobs or display. Everything about it is set by the computer, and it forgets all of it when it restarts. TTWC keeps every setting and sends them all again whenever the radio starts up. See [How TTWC works](../explanation/how-ttwc-works.md).

## What it does

- Large frequency display, typed entry, mouse-wheel tuning and a tuning knob you can drag round
- S-meter
- Modes LSB, USB, CW, AM and FM
- All 34 of the Pegasus's receive filters, from 300 Hz to 8 kHz
- Band buttons for 160 m to 10 m
- Volume, RF gain, squelch, noise blanker, AGC (slow, medium, fast), noise reduction, auto notch and attenuator
- The Model 302 keypad and knob, if you have one: its entries show on the page
- VFO A and B, RIT, and up to 100 memories
- WSJT-X and loggers can control it, and WSJT-X can transmit once you unlock it. See [Use WSJT-X](../how-to/wsjt-x.md)
- **Four looks**, chosen from the **View** list: Standard, Front panel, Modern and Mixed. See [The views](../reference/views.md)

## What it does not do yet

- Transmit voice, CW or FM
- DX spots, logging, or showing WSJT-X's decodes
- Mac, Linux or Docker builds: Windows only for now

## No internet needed

TTWC talks to the radio over a serial cable and serves its page from your own PC. Nothing in it reaches out to the internet.
