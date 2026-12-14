"""
Synergy Magic Trackpad Bridge - macOS companion (mac_receiver.py)

Runs on the Mac (the Synergy client). It connects to the Windows app over TCP
and carries out what the trackpad does on Windows:
  - pixel-precise scrolling ("S|dx|dy")
  - gestures ("G|ACTION"): pinch to zoom, 3-finger swipes for Spaces,
    Mission Control and App Expose

Requirements:
  pip3 install pyobjc-framework-Quartz

Permissions:
  Give Terminal (or python3, if you run it another way) Accessibility
  permission: System Settings -> Privacy & Security -> Accessibility.
  The first gesture may also ask to let it control "System Events": allow it.

Usage:
  1. Set WINDOWS_SERVER_IP below to your Windows PC's IP address.
  2. python3 macos/mac_receiver.py
"""

import socket
import subprocess
import time
import Quartz

WINDOWS_SERVER_IP = "192.168.1.100"  # <-- Set this to your Windows PC's IP address
TCP_PORT = 54321  # Must match the TCP port in the Windows app's settings (default 54321)

def send_pixel_scroll(dx: int, dy: int):
    event = Quartz.CGEventCreateScrollWheelEvent(
        None,
        Quartz.kCGScrollEventUnitPixel,
        2,
        dy,
        dx
    )
    Quartz.CGEventPost(Quartz.kCGHIDEventTap, event)

def trigger_mac_shortcut(action: str):
    scripts = {
        "SPACE_LEFT":  'tell application "System Events" to key code 123 using control down',
        "SPACE_RIGHT": 'tell application "System Events" to key code 124 using control down',
        "MISSION_CTRL":'tell application "System Events" to key code 126 using control down',
        "APP_EXPOSE":  'tell application "System Events" to key code 125 using control down',
        "ZOOM_IN":     'tell application "System Events" to key code 24 using command down',
        "ZOOM_OUT":    'tell application "System Events" to key code 27 using command down',
    }
    cmd = scripts.get(action)
    if cmd:
        subprocess.Popen(["osascript", "-e", cmd])

def main():
    while True:
        try:
            print(f"Connecting to Windows Touchpad Server at {WINDOWS_SERVER_IP}:{TCP_PORT}...")
            with socket.create_connection((WINDOWS_SERVER_IP, TCP_PORT), timeout=5) as sock:
                sock.settimeout(None); sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
                print("CONNECTED to Windows Bridge! Waiting for gestures & pixel scrolls...\n")
                buffer = ""
                while True:
                    chunk = sock.recv(1024)
                    if not chunk:
                        break
                    buffer += chunk.decode("utf-8", errors="ignore")
                    while "\n" in buffer:
                        line, buffer = buffer.split("\n", 1)
                        line = line.strip()
                        if not line:
                            continue
                        parts = line.split("|")
                        if parts[0] == "S" and len(parts) == 3:
                            send_pixel_scroll(int(parts[1]), int(parts[2]))
                        elif parts[0] == "G" and len(parts) == 2:
                            print(f"--> Gesture: {parts[1]}")
                            trigger_mac_shortcut(parts[1])
        except Exception as e:
            print(f"Reconnecting in 2s ({e})...")
            time.sleep(2)

if __name__ == "__main__":
    main()
