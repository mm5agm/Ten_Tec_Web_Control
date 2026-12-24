# Ten-Tec Web Control

Browser control for Ten-Tec radios, a sister project to
[Yaesu Web Control](https://github.com/mm5agm/Yaesu_Web_Control) and
[Icom Web Control](https://github.com/mm5agm/Icom_Web_Control).

**Status:** stage 1, receive only on the Pegasus 550. Not yet tried on a real radio.
The app will not send any transmit command (see `IsAllowed` in
[PegasusProtocol.cs](src/TenTecWebControl/Pegasus/PegasusProtocol.cs)).

## Running it (stage 1 test)

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet run --project src/TenTecWebControl
```

Then open http://localhost:5080, choose the Pegasus's COM port and press Connect.
Choose **SIM** to try the page without a radio. Settings are kept in
`%LOCALAPPDATA%\MM5AGM\Ten-Tec Web Control\settings.json`.

The **View** list at the top of the page picks one of four layouts: **Standard** (the
one it opens with: the radio's display with buttons, sliders and a keypad), **Front panel**
(looks like the radio), **Modern** (large buttons and sliders) and **Mixed** (the radio's
display with modern controls). **Display** sets the colour of the radio's display.

Radios being looked at:

- Pegasus (Model 550)
- Jupiter (Model 538)

The plan so far is in [docs/design/tentec-jupiter-feasibility.md](docs/design/tentec-jupiter-feasibility.md).

## Manual

The user manual is online at https://mm5agm.co.uk/Ten_Tec_Web_Control/. Its source is in
[manual/](manual/), built with MkDocs Material. Each release also puts it in the app, where
the **Manual** link opens it, and republishes the online copy. To build it yourself:

```
pip install -r scripts/manual/requirements.txt
python -m mkdocs build --strict
```

## Licence

GPL-3.0. See [LICENSE](LICENSE).
