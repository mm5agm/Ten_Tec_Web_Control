# Troubleshooting

## "No reply from the radio. Is it switched on, and is this the right port?"

TTWC opened the port, asked the radio to restart, and heard nothing for 5 seconds.

- Check the radio is switched on.
- Check you chose the right COM port. Unplug the serial or USB adapter and see which port leaves the list (click the list again to refresh it).
- The cable must carry the RTS and CTS lines: the Pegasus uses hardware flow control. A three-wire cable will not work.
- Close any other program that may have the port open, such as Ten-Tec's own software.

## "The radio did not start its radio program"

The radio answered in its start-up (DSP) mode, but did not start its radio program when asked. Switch the radio off and on, and connect again.

## The status says "No reply from the radio" after it was working

The radio stopped sending its S-meter. Check the cable and power. If the radio restarts by itself, TTWC notices and sends all its settings again; the **Messages** list says so.

## The page says "The app is not running"

The TTWC window on the PC was closed, or the PC went to sleep. Start TTWC again; the page reconnects on its own.

## NR and Notch are greyed out

They only work in SSB and CW. In AM and FM they are switched off.

## Messages

Open **Messages** at the bottom of the page to see what TTWC has done: ports opened, radio restarts, errors. Copy them into your post when you report a problem.

## Reporting a problem

Post in [Discussions](https://github.com/mm5agm/Ten_Tec_Web_Control/discussions) with:

- the TTWC version (top left of the page)
- what you did, what you expected, and what happened
- the Messages list
