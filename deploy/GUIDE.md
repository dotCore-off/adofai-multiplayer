# Install the server on Debian 13

The mod always connects to `57.128.22.118`, on TCP port **27500**. This guide installs the server on that machine. There is nothing to compile, and no need to install .NET: it is included.

## 1. Connect to the machine

From your PC, in PowerShell:

```
ssh debian@57.128.22.118
```

Replace `debian` with your own user if it is a different one. This user must be allowed to use `sudo`.

## 2. Install

On the machine, paste these three lines:

```bash
sudo apt-get update && sudo apt-get install -y curl
curl -fL https://github.com/dotCore-off/adofai-multiplayer/releases/latest/download/TournoiDelom-Server-linux-x64.tar.gz | tar xz
sudo bash tournoidelom-server/install.sh
```

The installation ends with "The server is running on port 27500." From then on, the server restarts by itself, after a crash as well as after a reboot of the machine.

### Or with Docker

Choose one method or the other, not both: they use the same port.

```bash
sudo apt-get install -y git
git clone https://github.com/dotCore-off/adofai-multiplayer
cd adofai-multiplayer
sudo docker build -f src/Server/Dockerfile -t tournoidelom .
sudo docker run -d --name tournoidelom --restart unless-stopped -p 27500:27500 tournoidelom
```

To update, in the same folder:

```bash
git pull
sudo docker build -f src/Server/Dockerfile -t tournoidelom .
sudo docker rm -f tournoidelom
sudo docker run -d --name tournoidelom --restart unless-stopped -p 27500:27500 tournoidelom
```

`sudo docker logs -f tournoidelom` shows what is going on.

**"permission denied while trying to connect to the docker API"**: your user is not allowed to use Docker. Add `sudo` before the command, as above.

## 3. Open port 27500

- **`ufw` on the machine**: if it is active, the script has already opened the port. Docker opens it by itself, without going through `ufw`.
- **Another firewall on the machine** (nftables, iptables): allow incoming connections on TCP port 27500.
- **Firewall of the hosting provider**: if it is turned on in your customer account, add a rule that allows TCP port 27500.

## 4. Check from your PC

In PowerShell:

```
Test-NetConnection 57.128.22.118 -Port 27500
```

`TcpTestSucceeded : True` means that players can connect. Start the game, press F8, enter a name and click **Connect**.

## Update

With Docker, the commands are in step 2. Otherwise, run the last two lines of step 2 again. This closes the open rooms, so avoid doing it during a match.

The mod and the server must use the same version of the protocol. When they no longer do, the server tells players as they connect: update both.

## Day to day

These commands, like those in the rest of this guide, are for the installation without Docker.

| To do | Command |
|---|---|
| See whether the server is running | `systemctl status tournoidelom` |
| Follow what is going on | `journalctl -u tournoidelom -f` |
| Restart | `sudo systemctl restart tournoidelom` |
| Stop | `sudo systemctl stop tournoidelom` |

## If it doesn't work

- **`TcpTestSucceeded : False` although the server is running**: a firewall blocks the port, see step 3.
- **The server doesn't start**: `journalctl -u tournoidelom -n 50` gives the reason. "Cannot open port 27500" means that another program already uses this port; `sudo ss -ltnp 'sport = :27500'` shows which one.
- **The port answers but the game doesn't connect**: on the machine, `python3 tournoidelom-server/check.py 127.0.0.1 27500` connects like a player and creates a room.

## Uninstall

```bash
sudo systemctl disable --now tournoidelom
sudo rm -r /opt/tournoidelom /etc/systemd/system/tournoidelom.service
sudo systemctl daemon-reload
```

`ufw` keeps its rule: `sudo ufw delete allow 27500/tcp` removes it.
