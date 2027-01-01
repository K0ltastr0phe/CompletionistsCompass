"""Decrypt a Hollow Knight .dat save."""

import base64
import json
from pathlib import Path

from cryptography.hazmat.primitives.ciphers import Cipher, algorithms, modes
from cryptography.hazmat.primitives.padding import PKCS7

KEY = b"UKu52ePUBwetZ9wNX88o54dnfKRu0T1l"


def read_varint(data, offset):
    value = 0
    shift = 0
    while True:
        if offset >= len(data):
            raise ValueError("save ended inside the length prefix")
        byte = data[offset]
        offset += 1
        value |= (byte & 0x7F) << shift
        if byte & 0x80 == 0:
            return value, offset
        shift += 7
        if shift > 35:
            raise ValueError("length prefix is too long")


def decrypt_dat(path):
    raw = Path(path).read_bytes()
    if len(raw) < 24:
        raise ValueError("file is too short to be a Hollow Knight save")
    _, offset = read_varint(raw, 22)
    payload = base64.b64decode(raw[offset:])
    decryptor = Cipher(algorithms.AES(KEY), modes.ECB()).decryptor()
    padded = decryptor.update(payload) + decryptor.finalize()
    unpadder = PKCS7(128).unpadder()
    plain = unpadder.update(padded) + unpadder.finalize()
    return json.loads(plain.decode("utf-8"))


def encrypt_dat(save):
    """Build a .dat the same way add-fixture expects, for the offline round trip."""
    plain = json.dumps(save, separators=(",", ":")).encode("utf-8")
    padder = PKCS7(128).padder()
    padded = padder.update(plain) + padder.finalize()
    encryptor = Cipher(algorithms.AES(KEY), modes.ECB()).encryptor()
    payload = base64.b64encode(encryptor.update(padded) + encryptor.finalize())
    length = len(payload)
    varint = bytearray()
    while True:
        byte = length & 0x7F
        length >>= 7
        if length:
            varint.append(byte | 0x80)
        else:
            varint.append(byte)
            break
    return bytes(22) + bytes(varint) + payload
