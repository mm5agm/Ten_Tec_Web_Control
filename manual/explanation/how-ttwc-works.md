# How TTWC works

TTWC is a small program that runs on the PC the radio is plugged into. It does two jobs:

1. **It talks to the radio** over the serial port, and
2. **it serves a web page** on port 5080, which any browser on the PC or your home network can open.

The web page never talks to the radio itself. It asks TTWC for the radio's state a few times a second, and sends TTWC each change you make. TTWC checks every value is in range before it sends it on.

## TTWC holds the settings

Most radios remember their own frequency and settings, and a control program reads them. The Pegasus remembers nothing, so TTWC is the one place the settings live. It saves them to `settings.json` on the PC, so after a restart of TTWC or of the radio they are sent again and the radio comes back as you left it.

## Starting the radio

When you press Connect, TTWC asks the radio to restart. If the radio comes up in its start-up mode, TTWC tells it to run its radio program. Once the radio says it has started, TTWC switches its transmitter off, reads its version, sends every setting and starts showing the S-meter.

## Views are only looks

Standard, Front panel, Modern and Mixed are four layouts of the same page. They send the same commands, so switching view never changes anything on the radio. The view you choose is kept by your browser, not by TTWC.
