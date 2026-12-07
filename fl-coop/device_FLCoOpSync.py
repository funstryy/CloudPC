# name=FLCoOp Sync (Live 2-Way)
# receiveFrom=FLCoOp-IN
# url=https://github.com/funstryy/cloudpc-host

"""
FLCoOp Live 2-Way State Sync Script for FL Studio 2026.
Syncs Mixer faders/pans/mutes/solos/names, Channel Rack step sequencer grids
(up to 64 steps), Channel volumes/pans/pitches/mutes/routing/names, and
Playlist track mutes/solos/names in real time (<50ms) over FLCoOp-IN / FLCoOp-OUT
while keeping independent playheads and independent audio on Host & VM!
"""

import device
import mixer
import channels
import playlist
import patterns
import general

SYSEX_PREFIX = [0xF0, 0x7D, 0x46, 0x4C]  # F0 7D 'F' 'L'

# Opcodes
OP_MIX_VOL    = 0x01
OP_MIX_PAN    = 0x02
OP_MIX_MUTE   = 0x03
OP_MIX_SOLO   = 0x04
OP_MIX_NAME   = 0x05

OP_CH_STEP    = 0x10
OP_CH_VOL     = 0x11
OP_CH_PAN     = 0x12
OP_CH_PITCH   = 0x13
OP_CH_MUTE    = 0x14
OP_CH_FX      = 0x15
OP_CH_NAME    = 0x16

OP_PL_MUTE    = 0x20
OP_PL_SOLO    = 0x21
OP_PL_NAME    = 0x22

MAX_MIX_TRACKS = 65   # Master (0) + Tracks 1..64
MAX_PL_TRACKS  = 32   # Playlist tracks 1..32
MAX_STEPS      = 64   # Step sequencer steps per channel

# Local state snapshots for dirty-diffing + anti-echo guard
_mix_vol  = {}
_mix_pan  = {}
_mix_mute = {}
_mix_solo = {}
_mix_name = {}

_ch_vol   = {}
_ch_pan   = {}
_ch_pitch = {}
_ch_mute  = {}
_ch_fx    = {}
_ch_name  = {}
_ch_steps = {}  # (pat, ch, step) -> 0/1

_pl_mute  = {}
_pl_solo  = {}
_pl_name  = {}

_initialized = False
_tick = 0


def _f2u14(val, lo=0.0, hi=1.0):
    t = (val - lo) / (hi - lo)
    if t < 0.0:
        t = 0.0
    elif t > 1.0:
        t = 1.0
    iv = int(round(t * 16383.0))
    return (iv >> 7) & 0x7F, iv & 0x7F


def _u14f(hi7, lo7, lo=0.0, hi=1.0):
    iv = ((hi7 & 0x7F) << 7) | (lo7 & 0x7F)
    return lo + (iv / 16383.0) * (hi - lo)


def _send_sysex(op, payload):
    if not device.isAssigned():
        return
    msg = SYSEX_PREFIX + [op & 0x7F] + [b & 0x7F for b in payload] + [0xF7]
    try:
        device.midiOutSysex(bytes(msg))
    except Exception:
        pass


def _encode_ascii(s, max_len=32):
    out = []
    for ch in s[:max_len]:
        c = ord(ch)
        if 32 <= c <= 126:
            out.append(c)
    return out


def _decode_ascii(data):
    return ''.join(chr(b) for b in data if 32 <= b <= 126)


def _snapshot_all():
    global _initialized
    try:
        for i in range(MAX_MIX_TRACKS):
            _mix_vol[i]  = _f2u14(mixer.getTrackVolume(i), 0.0, 1.0)
            _mix_pan[i]  = _f2u14(mixer.getTrackPan(i), -1.0, 1.0)
            _mix_mute[i] = 1 if mixer.isTrackMuted(i) else 0
            _mix_solo[i] = 1 if mixer.isTrackSolo(i) else 0
            _mix_name[i] = mixer.getTrackName(i)

        pat = patterns.patternNumber()
        cc = min(channels.channelCount(), 64)
        for ch in range(cc):
            _ch_vol[ch]   = _f2u14(channels.getChannelVolume(ch), 0.0, 1.0)
            _ch_pan[ch]   = _f2u14(channels.getChannelPan(ch), -1.0, 1.0)
            _ch_pitch[ch] = _f2u14(channels.getChannelPitch(ch), -1.0, 1.0)
            _ch_mute[ch]  = 1 if channels.isChannelMuted(ch) else 0
            _ch_fx[ch]    = channels.getTargetFxTrack(ch)
            _ch_name[ch]  = channels.getChannelName(ch)
            for s in range(MAX_STEPS):
                _ch_steps[(pat, ch, s)] = 1 if channels.getGridBit(ch, s) else 0

        for t in range(1, MAX_PL_TRACKS + 1):
            _pl_mute[t] = 1 if playlist.isTrackMuted(t) else 0
            _pl_solo[t] = 1 if playlist.isTrackSolo(t) else 0
            _pl_name[t] = playlist.getTrackName(t)

        _initialized = True
    except Exception:
        pass


def OnInit():
    print("FLCoOp Sync (Live 2-Way) initialized! Independent playheads + live state sync active.")
    _snapshot_all()


def OnDeInit():
    print("FLCoOp Sync (Live 2-Way) stopped.")


def OnIdle():
    global _tick
    if not _initialized:
        _snapshot_all()
        return

    _tick += 1
    try:
        # 1. Poll Mixer tracks (fast pass every tick)
        for i in range(MAX_MIX_TRACKS):
            v = _f2u14(mixer.getTrackVolume(i), 0.0, 1.0)
            if _mix_vol.get(i) != v:
                _mix_vol[i] = v
                _send_sysex(OP_MIX_VOL, [i, v[0], v[1]])

            p = _f2u14(mixer.getTrackPan(i), -1.0, 1.0)
            if _mix_pan.get(i) != p:
                _mix_pan[i] = p
                _send_sysex(OP_MIX_PAN, [i, p[0], p[1]])

            m = 1 if mixer.isTrackMuted(i) else 0
            if _mix_mute.get(i) != m:
                _mix_mute[i] = m
                _send_sysex(OP_MIX_MUTE, [i, m])

            so = 1 if mixer.isTrackSolo(i) else 0
            if _mix_solo.get(i) != so:
                _mix_solo[i] = so
                _send_sysex(OP_MIX_SOLO, [i, so])

        # 2. Poll Channel Rack controls & 64-step sequencer grid
        pat = patterns.patternNumber()
        cc = min(channels.channelCount(), 64)
        for ch in range(cc):
            v = _f2u14(channels.getChannelVolume(ch), 0.0, 1.0)
            if _ch_vol.get(ch) != v:
                _ch_vol[ch] = v
                _send_sysex(OP_CH_VOL, [ch, v[0], v[1]])

            p = _f2u14(channels.getChannelPan(ch), -1.0, 1.0)
            if _ch_pan.get(ch) != p:
                _ch_pan[ch] = p
                _send_sysex(OP_CH_PAN, [ch, p[0], p[1]])

            pi = _f2u14(channels.getChannelPitch(ch), -1.0, 1.0)
            if _ch_pitch.get(ch) != pi:
                _ch_pitch[ch] = pi
                _send_sysex(OP_CH_PITCH, [ch, pi[0], pi[1]])

            m = 1 if channels.isChannelMuted(ch) else 0
            if _ch_mute.get(ch) != m:
                _ch_mute[ch] = m
                _send_sysex(OP_CH_MUTE, [ch, m])

            fx = channels.getTargetFxTrack(ch)
            if _ch_fx.get(ch) != fx and 0 <= fx <= 125:
                _ch_fx[ch] = fx
                _send_sysex(OP_CH_FX, [ch, fx])

            for s in range(MAX_STEPS):
                b = 1 if channels.getGridBit(ch, s) else 0
                key = (pat, ch, s)
                prev = _ch_steps.get(key)
                if prev is None:
                    _ch_steps[key] = b
                elif prev != b:
                    _ch_steps[key] = b
                    _send_sysex(OP_CH_STEP, [ch, s, b])

        # 3. Poll Playlist tracks & Track/Channel names every 5th tick (~250ms)
        if (_tick % 5) == 0:
            for i in range(MAX_MIX_TRACKS):
                nm = mixer.getTrackName(i)
                if _mix_name.get(i) != nm:
                    _mix_name[i] = nm
                    _send_sysex(OP_MIX_NAME, [i] + _encode_ascii(nm))

            for ch in range(cc):
                nm = channels.getChannelName(ch)
                if _ch_name.get(ch) != nm:
                    _ch_name[ch] = nm
                    _send_sysex(OP_CH_NAME, [ch] + _encode_ascii(nm))

            for t in range(1, MAX_PL_TRACKS + 1):
                m = 1 if playlist.isTrackMuted(t) else 0
                if _pl_mute.get(t) != m:
                    _pl_mute[t] = m
                    _send_sysex(OP_PL_MUTE, [t, m])

                so = 1 if playlist.isTrackSolo(t) else 0
                if _pl_solo.get(t) != so:
                    _pl_solo[t] = so
                    _send_sysex(OP_PL_SOLO, [t, so])

                nm = playlist.getTrackName(t)
                if _pl_name.get(t) != nm:
                    _pl_name[t] = nm
                    _send_sysex(OP_PL_NAME, [t] + _encode_ascii(nm))
    except Exception:
        pass


def OnSysEx(event):
    data = event.sysex
    if not data or len(data) < 7:
        return
    if data[0] != 0xF0 or data[1] != 0x7D or data[2] != 0x46 or data[3] != 0x4C:
        return

    event.handled = True
    op = data[4]
    payload = data[5:-1]

    try:
        # Mixer ops
        if op == OP_MIX_VOL and len(payload) >= 3:
            i, hi7, lo7 = payload[0], payload[1], payload[2]
            if 0 <= i < MAX_MIX_TRACKS:
                _mix_vol[i] = (hi7, lo7)
                mixer.setTrackVolume(i, _u14f(hi7, lo7, 0.0, 1.0))

        elif op == OP_MIX_PAN and len(payload) >= 3:
            i, hi7, lo7 = payload[0], payload[1], payload[2]
            if 0 <= i < MAX_MIX_TRACKS:
                _mix_pan[i] = (hi7, lo7)
                mixer.setTrackPan(i, _u14f(hi7, lo7, -1.0, 1.0))

        elif op == OP_MIX_MUTE and len(payload) >= 2:
            i, m = payload[0], payload[1]
            if 0 <= i < MAX_MIX_TRACKS:
                _mix_mute[i] = m
                if (1 if mixer.isTrackMuted(i) else 0) != m:
                    mixer.muteTrack(i, m)

        elif op == OP_MIX_SOLO and len(payload) >= 2:
            i, so = payload[0], payload[1]
            if 0 <= i < MAX_MIX_TRACKS:
                _mix_solo[i] = so
                if (1 if mixer.isTrackSolo(i) else 0) != so:
                    mixer.soloTrack(i, so)

        elif op == OP_MIX_NAME and len(payload) >= 1:
            i = payload[0]
            nm = _decode_ascii(payload[1:])
            if 0 <= i < MAX_MIX_TRACKS:
                _mix_name[i] = nm
                mixer.setTrackName(i, nm)

        # Channel Rack ops
        elif op == OP_CH_STEP and len(payload) >= 3:
            ch, s, b = payload[0], payload[1], payload[2]
            if 0 <= ch < channels.channelCount() and 0 <= s < MAX_STEPS:
                pat = patterns.patternNumber()
                _ch_steps[(pat, ch, s)] = b
                channels.setGridBit(ch, s, b)

        elif op == OP_CH_VOL and len(payload) >= 3:
            ch, hi7, lo7 = payload[0], payload[1], payload[2]
            if 0 <= ch < channels.channelCount():
                _ch_vol[ch] = (hi7, lo7)
                channels.setChannelVolume(ch, _u14f(hi7, lo7, 0.0, 1.0))

        elif op == OP_CH_PAN and len(payload) >= 3:
            ch, hi7, lo7 = payload[0], payload[1], payload[2]
            if 0 <= ch < channels.channelCount():
                _ch_pan[ch] = (hi7, lo7)
                channels.setChannelPan(ch, _u14f(hi7, lo7, -1.0, 1.0))

        elif op == OP_CH_PITCH and len(payload) >= 3:
            ch, hi7, lo7 = payload[0], payload[1], payload[2]
            if 0 <= ch < channels.channelCount():
                _ch_pitch[ch] = (hi7, lo7)
                channels.setChannelPitch(ch, _u14f(hi7, lo7, -1.0, 1.0))

        elif op == OP_CH_MUTE and len(payload) >= 2:
            ch, m = payload[0], payload[1]
            if 0 <= ch < channels.channelCount():
                _ch_mute[ch] = m
                if (1 if channels.isChannelMuted(ch) else 0) != m:
                    channels.muteChannel(ch)

        elif op == OP_CH_FX and len(payload) >= 2:
            ch, fx = payload[0], payload[1]
            if 0 <= ch < channels.channelCount() and 0 <= fx <= 125:
                _ch_fx[ch] = fx
                channels.setTargetFxTrack(ch, fx)

        elif op == OP_CH_NAME and len(payload) >= 1:
            ch = payload[0]
            nm = _decode_ascii(payload[1:])
            if 0 <= ch < channels.channelCount():
                _ch_name[ch] = nm
                channels.setChannelName(ch, nm)

        # Playlist ops
        elif op == OP_PL_MUTE and len(payload) >= 2:
            t, m = payload[0], payload[1]
            if 1 <= t <= MAX_PL_TRACKS:
                _pl_mute[t] = m
                if (1 if playlist.isTrackMuted(t) else 0) != m:
                    playlist.muteTrack(t)

        elif op == OP_PL_SOLO and len(payload) >= 2:
            t, so = payload[0], payload[1]
            if 1 <= t <= MAX_PL_TRACKS:
                _pl_solo[t] = so
                if (1 if playlist.isTrackSolo(t) else 0) != so:
                    playlist.soloTrack(t)

        elif op == OP_PL_NAME and len(payload) >= 1:
            t = payload[0]
            nm = _decode_ascii(payload[1:])
            if 1 <= t <= MAX_PL_TRACKS:
                _pl_name[t] = nm
                playlist.setTrackName(t, nm)
    except Exception:
        pass
