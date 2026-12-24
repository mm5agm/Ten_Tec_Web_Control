# Quick start

1. **Connect the radio.** The Pegasus connects to a serial port (or a USB-to-serial adapter). TTWC uses the radio's fixed settings: 57600 baud, 8 data bits, no parity, 1 stop bit, RTS/CTS flow control. You don't set any of these.
2. **Switch the radio on.**
3. **Start TTWC** from the desktop or Start menu. A small window opens (leave it open: closing it stops TTWC) and your browser opens the page at `http://localhost:5080`.
4. **Choose the port** in the list at the top right, then press **Connect**.

The status next to the buttons shows what is happening:

| Status | Meaning |
|--------|---------|
| Connecting to COM*n* | Opening the port |
| Starting the radio program | The radio was in its start-up mode; TTWC is starting its radio program |
| Receiving (VER ...) | Connected. The radio's version is in brackets |
| No reply from the radio | The radio stopped answering |
| An error message, in red | Something failed; see [Troubleshooting](../how-to/troubleshooting.md) |

Once it says **Receiving**, TTWC has sent every setting to the radio and you can tune.

5. **Tune.** Type a frequency in the display and press Enter, scroll the mouse wheel over the display, or press a band button.
6. **Pick a look.** Use the **View** list at the top: Standard, Front panel, Modern or Mixed. See [The views](../reference/views.md).

!!! tip "No radio to hand?"

    Choose **SIM** in the port list. It is a simulated Pegasus, so you can try every control. See [Try TTWC without a radio](../how-to/try-without-a-radio.md).
