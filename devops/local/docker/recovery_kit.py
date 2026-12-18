"""Portable, passphrase-encrypted recovery material. Only the legacy reader uses loose files."""

import base64
import hashlib
import json
import os
import secrets
import stat
from dataclasses import dataclass

NAME = "recovery.dby"
MAGIC = b"DayByDay-Kit\x01"
MAX_SIZE = 16384


def read_file(path, limit=MAX_SIZE):
    # Removable media may expose synthetic owners and permissions.
    error = f"Missing or invalid recovery kit file ({path.name})."
    try:
        fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
        with os.fdopen(fd, "rb") as file:
            info = os.fstat(fd)
            if not stat.S_ISREG(info.st_mode) or not 0 < info.st_size <= limit:
                raise SystemExit(error)
            data = file.read(limit + 1)
            if len(data) != info.st_size:
                raise SystemExit(error)
            return data
    except OSError:
        raise SystemExit(error) from None


def decode_key(value):
    try:
        raw = base64.b64decode(value.strip(), validate=True)
    except ValueError:
        raw = b""
    if len(raw) != 32:
        raise SystemExit("Invalid recovery key.")
    return raw


@dataclass(frozen=True, repr=False)
class Material:
    recovery: bytes
    identity: bytes
    public: bytes

    @property
    def fingerprint(self):
        return hashlib.sha256(self.public).hexdigest()

    @property
    def key(self):
        return base64.b64encode(self.recovery)

    def validate(self, fingerprint):
        if len(self.recovery) != 32 or not (
            0 < len(self.identity) <= 4096 and 0 < len(self.public) <= 4096
        ):
            raise SystemExit("Invalid recovery kit contents.")
        if self.fingerprint != fingerprint:
            raise SystemExit("Recovery kit fingerprint mismatch.")


def legacy(folder):
    material = Material(
        decode_key(read_file(folder / "key", 256)),
        read_file(folder / "identity", 4096),
        read_file(folder / "verify.pem", 4096),
    )
    material.validate(read_file(folder / "verify.sha256", 128).strip().decode("ascii"))
    return material


def cipher(passphrase, salt):
    try:
        from cryptography.hazmat.primitives.ciphers.aead import AESGCM
        from cryptography.hazmat.primitives.kdf.scrypt import Scrypt
    except ImportError:
        raise SystemExit(
            "Kit encryption requires Python cryptography. Run ./setup.sh --prerequisites-only."
        ) from None
    # Version 1 fixes all cost parameters, independent of the untrusted file.
    kdf = Scrypt(salt=salt, length=32, n=2**17, r=8, p=1)
    return AESGCM(kdf.derive(passphrase.encode("utf-8")))


def encrypt(material, passphrase):
    material.validate(material.fingerprint)
    payload = json.dumps(
        dict(
            key=material.key.decode("ascii"),
            identity=base64.b64encode(material.identity).decode("ascii"),
            public=base64.b64encode(material.public).decode("ascii"),
            fingerprint=material.fingerprint,
        )
    ).encode()
    salt, nonce = secrets.token_bytes(16), secrets.token_bytes(12)
    header = MAGIC + salt + nonce
    return header + cipher(passphrase, salt).encrypt(nonce, payload, header)


def decrypt(data, passphrase):
    start = len(MAGIC)
    end = start + 16 + 12
    if not data.startswith(MAGIC) or not end + 16 < len(data) <= MAX_SIZE:
        raise SystemExit("Invalid or unsupported recovery.dby file.")
    header = data[:end]
    aead = cipher(passphrase, header[start : start + 16])
    from cryptography.exceptions import InvalidTag

    try:
        payload = json.loads(aead.decrypt(header[-12:], data[end:], header))
        material = Material(
            decode_key(payload["key"]),
            base64.b64decode(payload["identity"], validate=True),
            base64.b64decode(payload["public"], validate=True),
        )
        material.validate(payload["fingerprint"])
        return material
    except (InvalidTag, ValueError, TypeError, AttributeError, KeyError, RecursionError):
        raise SystemExit("Incorrect kit passphrase or damaged recovery.dby file.") from None
