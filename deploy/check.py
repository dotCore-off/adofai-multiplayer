#!/usr/bin/env python3
"""Checks that a server answers: connects and creates a private room. Example: python3 check.py 57.128.22.118 27500"""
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

    def wait(*kinds):
        while True:
            header = stream.read(4)
            if len(header) < 4:
                sys.exit("The server closed the connection.")
            message = json.loads(stream.read(struct.unpack(">I", header)[0]))
            if message["t"] == "ServerError":
                sys.exit("Refused: " + json.dumps(message["d"]))
            if message["t"] in kinds:
                return message["t"], message["d"]

    send("Hello", Protocol=PROTOCOL, Name="Check", KnowsAccounts=True)
    if wait("Welcome", "Accounts")[0] == "Accounts":
        print("OK, the server answers. It uses Steam accounts, so only the game can go further.")
        sys.exit()
    send("CreateRoom", Name="Check", IsPrivate=True, Password="check", MaxPlayers=2, Settings={})
    print("OK, room", wait("RoomState")[1]["Room"]["Id"])
