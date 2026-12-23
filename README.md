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

Radios being looked at:

- Pegasus (Model 550)
- Jupiter (Model 538)

The plan so far is in [docs/design/tentec-jupiter-feasibility.md](docs/design/tentec-jupiter-feasibility.md).

## Licence

GPL-3.0. See [LICENSE](LICENSE).
