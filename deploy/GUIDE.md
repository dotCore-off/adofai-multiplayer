# Installer le serveur sur Debian 13

Le mod se connecte toujours à `57.128.22.118`, sur le port TCP **27500**. Ce guide installe le serveur sur cette machine. Il n'y a rien à compiler, et pas besoin d'installer .NET : il est inclus.

## 1. Se connecter à la machine

Depuis votre PC, dans PowerShell :

```
ssh debian@57.128.22.118
```

Remplacez `debian` par votre utilisateur si ce n'est pas celui-là. Il doit pouvoir utiliser `sudo`.

## 2. Installer

Sur la machine, collez ces trois lignes :

```bash
sudo apt-get update && sudo apt-get install -y curl
curl -fL https://github.com/dotCore-off/adofai-multiplayer/releases/latest/download/TournoiDelom-Server-linux-x64.tar.gz | tar xz
sudo bash tournoidelom-server/install.sh
```

L'installation se termine par « Le serveur tourne sur le port 27500. » Le serveur redémarre ensuite tout seul, après un plantage comme après un redémarrage de la machine.

### Ou avec Docker

Choisissez l'une ou l'autre méthode, pas les deux : elles utilisent le même port.

```bash
sudo apt-get install -y git
git clone https://github.com/dotCore-off/adofai-multiplayer
cd adofai-multiplayer
sudo docker build -f src/Server/Dockerfile -t tournoidelom .
sudo docker run -d --name tournoidelom --restart unless-stopped -p 27500:27500 tournoidelom
```

Pour mettre à jour, dans le même dossier :

```bash
git pull
sudo docker build -f src/Server/Dockerfile -t tournoidelom .
sudo docker rm -f tournoidelom
sudo docker run -d --name tournoidelom --restart unless-stopped -p 27500:27500 tournoidelom
```

`sudo docker logs -f tournoidelom` affiche ce qu'il se passe.

**« permission denied while trying to connect to the docker API »** : votre utilisateur n'a pas le droit d'utiliser Docker. Ajoutez `sudo` devant la commande, comme ci-dessus.

## 3. Ouvrir le port 27500

- **`ufw` sur la machine** : s'il est actif, le script a déjà ouvert le port. Docker l'ouvre lui-même, sans passer par `ufw`.
- **Autre pare-feu sur la machine** (nftables, iptables) : autorisez le port TCP 27500 en entrée.
- **Pare-feu de l'hébergeur** : s'il est activé dans son espace client, ajoutez-y une règle qui autorise le port TCP 27500.

## 4. Vérifier depuis votre PC

Dans PowerShell :

```
Test-NetConnection 57.128.22.118 -Port 27500
```

`TcpTestSucceeded : True` veut dire que les joueurs peuvent se connecter. Lancez le jeu, appuyez sur F8, entrez un nom et cliquez sur **Connect**.

## Mettre à jour

Avec Docker, les commandes sont à l'étape 2. Sinon, reprenez les deux dernières lignes de l'étape 2. Les rooms ouvertes sont fermées, donc évitez de le faire pendant un match.

Le mod et le serveur doivent parler la même version du protocole. Si ce n'est plus le cas, le serveur l'annonce au joueur au moment de la connexion : mettez à jour les deux.

## Au quotidien

Ces commandes, comme celles de la suite, sont pour l'installation sans Docker.

| Besoin | Commande |
|---|---|
| Voir si le serveur tourne | `systemctl status tournoidelom` |
| Suivre ce qu'il se passe | `journalctl -u tournoidelom -f` |
| Redémarrer | `sudo systemctl restart tournoidelom` |
| Arrêter | `sudo systemctl stop tournoidelom` |

## Si ça ne marche pas

- **`TcpTestSucceeded : False` alors que le serveur tourne** : un pare-feu bloque le port, voir l'étape 3.
- **Le serveur ne démarre pas** : `journalctl -u tournoidelom -n 50` donne la raison. « Cannot open port 27500 » veut dire qu'un autre programme utilise déjà ce port ; `sudo ss -ltnp 'sport = :27500'` montre lequel.
- **Le port répond mais le jeu ne se connecte pas** : `python3 tournoidelom-server/check.py 127.0.0.1 27500`, sur la machine, se connecte comme un joueur et crée une room.

## Désinstaller

```bash
sudo systemctl disable --now tournoidelom
sudo rm -r /opt/tournoidelom /etc/systemd/system/tournoidelom.service
sudo systemctl daemon-reload
```

`ufw` garde sa règle : `sudo ufw delete allow 27500/tcp` la retire.
