# Use TTWC from a tablet or phone

TTWC listens on your home network as well as on the PC it runs on, on port **5080**.

1. Find the PC's network address. On the PC, open a Command Prompt and type `ipconfig`; look for **IPv4 Address**, for example `192.168.1.20`.
2. On the tablet or phone, open the browser and go to `http://192.168.1.20:5080` (with your PC's address).
3. The first time TTWC runs, Windows may ask whether to allow it through the firewall. Allow it on **private** networks only.

All three views fit a phone or tablet screen: the controls stack when the screen is narrow. Each device remembers its own view and colour.

!!! warning "Home network only"

    TTWC has no password yet. Never open port 5080 on your router. To use it away from home, use a VPN.

!!! note "Not yet tested"

    Using TTWC from a second device has not been tried yet. If it doesn't work for you, please say so in [Discussions](https://github.com/mm5agm/Ten_Tec_Web_Control/discussions).
