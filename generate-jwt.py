import base64
import hashlib
import hmac
import json
import os
import sys
import time

ISSUER = "scm-4107-order-service"
AUDIENCE = "scm-4107-clients"


def encode(value):
    raw = json.dumps(value, separators=(",", ":")).encode("utf-8")
    return base64.urlsafe_b64encode(raw).rstrip(b"=").decode("ascii")


def main():
    if len(sys.argv) != 2 or sys.argv[1] not in ("user", "admin"):
        print("Usage: python generate-jwt.py user|admin")
        raise SystemExit(2)

    secret = os.environ.get("JWT_SIGNING_KEY")
    if not secret:
        print("JWT_SIGNING_KEY environment variable is required.")
        raise SystemExit(2)

    role = "Administrator" if sys.argv[1] == "admin" else "User"
    subject = "admin" if sys.argv[1] == "admin" else "user"
    header = {"alg": "HS256", "typ": "JWT"}
    payload = {
        "sub": subject,
        "role": role,
        "iss": ISSUER,
        "aud": AUDIENCE,
        "iat": int(time.time()),
        "exp": int(time.time()) + 3600,
    }

    unsigned = f"{encode(header)}.{encode(payload)}"
    signature = hmac.new(secret.encode("utf-8"), unsigned.encode("ascii"), hashlib.sha256).digest()
    encoded_signature = base64.urlsafe_b64encode(signature).rstrip(b"=").decode("ascii")
    print(f"{unsigned}.{encoded_signature}")


if __name__ == "__main__":
    main()
