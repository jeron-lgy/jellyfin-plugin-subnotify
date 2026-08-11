#!/usr/bin/env python3
"""Print APK Signature Scheme v2/v3 certificate SHA-256 fingerprints."""

from __future__ import annotations

import argparse
import hashlib
import struct
from pathlib import Path


APK_SIG_BLOCK_MAGIC = b"APK Sig Block 42"
APK_SIGNATURE_SCHEME_IDS = {
    0x7109871A: "v2",
    0xF05368C0: "v3",
    0x1B93AD61: "v3.1",
}


def read_length_prefixed(value: bytes, offset: int) -> tuple[bytes, int]:
    if offset + 4 > len(value):
        raise ValueError("truncated length-prefixed value")
    length = struct.unpack_from("<I", value, offset)[0]
    start = offset + 4
    end = start + length
    if end > len(value):
        raise ValueError("length-prefixed value exceeds its container")
    return value[start:end], end


def iter_length_prefixed(value: bytes):
    offset = 0
    while offset < len(value):
        item, offset = read_length_prefixed(value, offset)
        yield item
    if offset != len(value):
        raise ValueError("invalid length-prefixed sequence")


def find_signing_block(apk: bytes) -> dict[int, bytes]:
    eocd_offset = apk.rfind(b"PK\x05\x06", max(0, len(apk) - 65557))
    if eocd_offset < 0 or eocd_offset + 20 > len(apk):
        raise ValueError("ZIP end-of-central-directory record not found")
    central_directory_offset = struct.unpack_from("<I", apk, eocd_offset + 16)[0]
    if central_directory_offset < 32 or central_directory_offset > len(apk):
        raise ValueError("invalid ZIP central-directory offset")

    footer_offset = central_directory_offset - 24
    block_size = struct.unpack_from("<Q", apk, footer_offset)[0]
    if apk[footer_offset + 8 : central_directory_offset] != APK_SIG_BLOCK_MAGIC:
        raise ValueError("APK v2/v3 signing block not found")
    block_offset = central_directory_offset - block_size - 8
    if block_offset < 0:
        raise ValueError("invalid APK signing-block size")
    if struct.unpack_from("<Q", apk, block_offset)[0] != block_size:
        raise ValueError("APK signing-block header/footer sizes differ")

    entries: dict[int, bytes] = {}
    offset = block_offset + 8
    while offset < footer_offset:
        if offset + 8 > footer_offset:
            raise ValueError("truncated APK signing-block entry")
        entry_size = struct.unpack_from("<Q", apk, offset)[0]
        offset += 8
        if entry_size < 4 or offset + entry_size > footer_offset:
            raise ValueError("invalid APK signing-block entry size")
        entry_id = struct.unpack_from("<I", apk, offset)[0]
        entries[entry_id] = apk[offset + 4 : offset + entry_size]
        offset += entry_size
    return entries


def signer_certificates(scheme_block: bytes, scheme_name: str):
    signers, end = read_length_prefixed(scheme_block, 0)
    if end != len(scheme_block):
        raise ValueError("unexpected bytes after APK signer sequence")
    for signer in iter_length_prefixed(signers):
        signed_data, offset = read_length_prefixed(signer, 0)
        if scheme_name != "v2":
            if offset + 8 > len(signer):
                raise ValueError("truncated APK v3 signer SDK range")
            offset += 8  # minimum and maximum SDK versions
        _, offset = read_length_prefixed(signer, offset)  # signatures
        _, offset = read_length_prefixed(signer, offset)  # public key
        if offset != len(signer):
            raise ValueError("unexpected bytes after APK signer")

        _, signed_offset = read_length_prefixed(signed_data, 0)  # digests
        certificates, signed_offset = read_length_prefixed(signed_data, signed_offset)
        if signed_offset > len(signed_data):
            raise ValueError("invalid APK signed-data structure")
        yield from iter_length_prefixed(certificates)


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("apk", type=Path)
    parser.add_argument("--expect-signer", help="expected lowercase SHA-256 certificate fingerprint")
    args = parser.parse_args()

    apk = args.apk.read_bytes()
    entries = find_signing_block(apk)
    fingerprints: set[str] = set()
    schemes: list[str] = []
    for scheme_id, scheme_name in APK_SIGNATURE_SCHEME_IDS.items():
        scheme_block = entries.get(scheme_id)
        if scheme_block is None:
            continue
        schemes.append(scheme_name)
        fingerprints.update(
            hashlib.sha256(certificate).hexdigest()
            for certificate in signer_certificates(scheme_block, scheme_name)
        )

    if not fingerprints:
        raise ValueError("APK has no v2/v3 signer certificates")
    print(f"file_sha256={hashlib.sha256(apk).hexdigest()}")
    print(f"signature_schemes={','.join(schemes)}")
    print(f"signer_sha256={','.join(sorted(fingerprints))}")
    if args.expect_signer and args.expect_signer.lower() not in fingerprints:
        raise ValueError("APK signer does not match the expected fingerprint")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
