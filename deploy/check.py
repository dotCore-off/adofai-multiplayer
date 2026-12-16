#!/usr/bin/env python3
"""Vérifie qu'un serveur répond : se connecte et crée une room privée. Exemple : python3 check.py 57.128.22.118 27500"""
import json
import socket
import struct
import sys

PROTOCOL = 6  # ProtocolInfo.Version

host, port = sys.argv[1], int(sys.argv[2])
with socket.create_connection((host, port), timeout=5) as s, s.makefile("rb") as stream:
    def send(kind, **data):
        body = json.dumps({"t": kind, "d": data}).encode()
        s.sendall(struct.pack(">I", len(body)) + body)

    def wait(kind):
        while True:
            header = stream.read(4)
            if len(header) < 4:
                sys.exit("The server closed the connection.")
            message = json.loads(stream.read(struct.unpack(">I", header)[0]))
            if message["t"] == "ServerError":
                sys.exit("Refused: " + json.dumps(message["d"]))
            if message["t"] == kind:
                return message["d"]

    send("Hello", Protocol=PROTOCOL, Name="Check")
    wait("Welcome")
    send("CreateRoom", Name="Check", IsPrivate=True, Password="check", MaxPlayers=2, Settings={})
    print("OK, room", wait("RoomState")["Room"]["Id"])
