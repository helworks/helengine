"""Control a HelEngine player's opt-in debug REST session over loopback."""
import argparse
import http.client
import json
import os
from pathlib import Path
from urllib.parse import urlencode


def main():
    """Send a synchronous command and report the presentation that acknowledged it."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--port", type=int, default=os.environ.get("HELENGINE_DEBUG_REST_PORT"))
    commands = parser.add_subparsers(dest="action", required=True)
    commands.add_parser("state")
    frame = commands.add_parser("frame")
    frame.add_argument("output", type=Path, help="destination BMP file")
    pointer = commands.add_parser("pointer")
    pointer.add_argument("phase", choices=("down", "move", "up"))
    pointer.add_argument("x", type=int)
    pointer.add_argument("y", type=int)
    args = parser.parse_args()
    token = os.environ.get("HELENGINE_DEBUG_REST_TOKEN")
    if not token or not args.port:
        parser.error("Set HELENGINE_DEBUG_REST_TOKEN and HELENGINE_DEBUG_REST_PORT for this session.")
    connection = http.client.HTTPConnection("127.0.0.1", args.port, timeout=15)
    try:
        route = "/" + args.action
        if args.action == "pointer":
            route += "?" + urlencode({"action": args.phase, "x": args.x, "y": args.y})
        connection.request("POST" if args.action == "pointer" else "GET", route,
                           headers={"Authorization": "Bearer " + token})
        response = connection.getresponse()
        body = response.read()
        if response.status != 200:
            raise SystemExit(f"HTTP {response.status}: {body.decode(errors='replace')}")
        if args.action == "frame":
            if response.getheader("Content-Type") != "image/bmp" or body[:2] != b"BM":
                raise ValueError("Invalid framebuffer response.")
            args.output.write_bytes(body)
            print(json.dumps({"frame": int(response.getheader("X-HelEngine-Frame")), "file": str(args.output.resolve())}))
        else:
            print(json.dumps(json.loads(body)))
    finally:
        connection.close()


if __name__ == "__main__":
    main()
