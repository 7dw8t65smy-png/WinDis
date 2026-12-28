"""Rebuild the original WinDis UI effects with the Python standard library."""
from array import array
from math import exp, sin, tau
from pathlib import Path
import sys
import wave

BASE = Path(__file__).resolve().parents[1] / "assets" / "sounds"
BASE.mkdir(parents=True, exist_ok=True)

# Short impact resonances with continuously decaying pitch bends, in Hz.
def glass(name, hz, bend, decay, brightness, length):
    rate = 44100
    pcm = array("h")
    for i in range(round(rate * length)):
        t = i / rate
        phase = tau * (hz * t + bend * .028 * (1 - exp(-t / .028)))
        envelope = (1 - exp(-t * 420)) * exp(-t / decay) * min(1, (length-t) * 55)
        partials = .69 * sin(phase) + .21 * sin(phase * 1.002)
        partials += brightness * sin(phase * 2.67) * exp(-t * 37)
        partials += .12 * sin(phase * 4.12) * exp(-t * 75)
        pcm.append(round(16500 * envelope * partials))
    if sys.byteorder == "big":
        pcm.byteswap()
    with wave.open(str(BASE / (name + ".wav")), "wb") as stream:
        stream.setparams((1, 2, rate, 0, "NONE", "NONE"))
        stream.writeframes(pcm.tobytes())

glass("touch", 670, 357, .040, .19, .23)
glass("inbox", 903, -269, .141, .18, .77)
glass("message", 786, -333, .082, .23, .50)
glass("connect", 827, -570, .095, .08, .55)
glass("disconnect", 463, 417, .090, .21, .53)
glass("alert", 344, 212, .136, .51, .78)
glass("power", 251, 388, .122, .16, .69)
glass("reminder", 1119, 244, .166, .13, .86)
glass("call", 735, -291, .191, .24, .98)
