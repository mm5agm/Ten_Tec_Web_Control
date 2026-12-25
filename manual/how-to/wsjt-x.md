# Use WSJT-X

WSJT-X can read and set the Pegasus's frequency and mode through TTWC, and key the radio to transmit. Loggers and other programs that speak Hamlib's "NET rigctl" can use the same port.

!!! danger "Transmit has never been tried on a real Pegasus"

    Everything on this page has been tested with TTWC's simulated radio only. Make your first transmissions into a **dummy load**, at low power, watching the radio, and be ready to switch it off. Please say in [Discussions](https://github.com/mm5agm/Ten_Tec_Web_Control/discussions) how it went, good or bad.

## 1. Connect the audio

WSJT-X uses its own sound card, so audio does not go through TTWC. On the Pegasus it goes through the 5-pin **ACCESSORY** socket on the front:

| Wire of the supplied cable (46176) | Use |
|------|-----|
| Yellow | Audio out of the radio, to the sound card's input |
| White | Audio into the radio, from the sound card's output |
| Black | PTT. Not needed: TTWC keys the radio through the serial cable |
| Red | Not used |

These colours are from the Ten-Tec manual. Check them against your own cable before you connect it. For receive only you can use the **LINE OUT** socket instead.

## 2. Set up WSJT-X

Start TTWC and connect to the radio first. Then in WSJT-X, **File > Settings > Radio**:

| Setting | Value |
|---------|-------|
| Rig | **Hamlib NET rigctl** |
| Network Server | `localhost:4532` |
| PTT Method | **CAT** |
| Mode | **Data/Pkt**, or USB |
| Split Operation | **Rig** or **Fake It** |

Press **Test CAT**; it should turn green. TTWC's page then shows **1 program connected** next to the port number.

On the **Audio** tab choose the sound card the radio is connected to.

When WSJT-X first chooses its data mode, TTWC sets USB and a 3000 Hz receive filter. You can change the filter afterwards. Switch **NR** and **Notch** off: both damage digital signals.

You can now receive. Nothing can transmit until you do the next step.

## 3. Transmit

1. Connect a dummy load. Set **Power** at the top of the page low; it starts at 10%.
2. Press **Unlock transmit** and read the warning. The page shows the frequency it is ready on, or why it can't transmit.
3. In WSJT-X press **Tune** for a second or two. The strip at the top of the page turns red and shows the seconds, and the forward and reflected power the radio reports.
4. Adjust **Audio in** on the page, and the **Pwr** slider in WSJT-X. The Ten-Tec manual says the radio's ALC light flashes when it reaches the power you have set.
5. Press **STOP** on the page at any time to stop transmitting and lock transmit again.

## What TTWC does to keep transmit safe

- Transmit is **locked** every time TTWC starts, and whenever the radio disconnects or restarts.
- It transmits in USB and LSB only, and only when the whole signal is inside an amateur band. The band edges are the widest used in any country: **keeping to your own licence is up to you**.
- One transmission can last 3 minutes at most.
- If the program that is transmitting closes or loses its connection, TTWC goes back to receive.
- If the radio stops answering, or doesn't transmit when told to, TTWC tells it to stop and locks transmit.
- If TTWC itself stops, the radio's own timer should end the transmission about 2.5 seconds later. TTWC never switches that timer off.
- Only programs on the PC running TTWC can use the port, unless you tick **Allow programs on other PCs**.

## If it doesn't work

**"Port 4532 is in use by another program."** Yaesu Web Control and Icom Web Control use the same port, and so does Hamlib's own rigctld. Close the other one; TTWC tries again every 2 seconds. To use a different port, set the environment variable `TTWC_CAT_PORT` before starting TTWC, and put the same number in WSJT-X.

**WSJT-X shows an error when it tries to transmit.** Look at the top of TTWC's page: transmit is probably locked, or the frequency is outside a band. **Messages**, at the bottom of the page, gives the reason.

**No power, or very little.** Check the sound card output, the audio wire, **Audio in** and **Power**.

## Not included yet

TTWC doesn't read WSJT-X's decodes, so there is no list of stations heard and no logging from WSJT-X contacts. CW, FM and voice transmit are not included either.
