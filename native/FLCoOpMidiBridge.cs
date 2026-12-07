// Copyright (c) 2026 funstryy. All Rights Reserved. Proprietary License (see LICENSE) - Personal use only; no reproduction, modification, or redistribution without written permission.
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace FLCoOpMidiBridge
{
    class Program
    {
        private const int CALLBACK_FUNCTION = 0x30000;
        private const uint MIM_DATA = 0x3C3;
        private const uint MIM_LONGDATA = 0x3C4;
        private const int SYSEX_BUF_SIZE = 1024;
        private const int NUM_BUFS = 16;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct MIDIINCAPS
        {
            public ushort wMid, wPid;
            public uint vDriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szPname;
            public uint dwSupport;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct MIDIOUTCAPS
        {
            public ushort wMid, wPid;
            public uint vDriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szPname;
            public ushort wTechnology, wVoices, wNotes, wChannelMask;
            public uint dwSupport;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MIDIHDR
        {
            public IntPtr lpData;
            public uint dwBufferLength, dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags;
            public IntPtr lpNext, reserved;
            public uint dwOffset;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public IntPtr[] dwReserved;
        }

        private delegate void MidiInProc(IntPtr hMidiIn, uint wMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2);

        [DllImport("winmm.dll")] private static extern int midiInGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Ansi)] private static extern int midiInGetDevCaps(int uDeviceID, out MIDIINCAPS lpCaps, int uSize);
        [DllImport("winmm.dll")] private static extern int midiInOpen(out IntPtr lphMidiIn, int uDeviceID, MidiInProc dwCallback, IntPtr dwInstance, int fdwOpen);
        [DllImport("winmm.dll")] private static extern int midiInPrepareHeader(IntPtr hMidiIn, IntPtr lpMidiInHdr, int uSize);
        [DllImport("winmm.dll")] private static extern int midiInAddBuffer(IntPtr hMidiIn, IntPtr lpMidiInHdr, int uSize);
        [DllImport("winmm.dll")] private static extern int midiInStart(IntPtr hMidiIn);

        [DllImport("winmm.dll")] private static extern int midiOutGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Ansi)] private static extern int midiOutGetDevCaps(int uDeviceID, out MIDIOUTCAPS lpCaps, int uSize);
        [DllImport("winmm.dll")] private static extern int midiOutOpen(out IntPtr lphMidiOut, int uDeviceID, IntPtr dwCallback, IntPtr dwInstance, int fdwOpen);
        [DllImport("winmm.dll")] private static extern int midiOutShortMsg(IntPtr hMidiOut, uint dwMsg);
        [DllImport("winmm.dll")] private static extern int midiOutPrepareHeader(IntPtr hMidiOut, IntPtr lpMidiOutHdr, int uSize);
        [DllImport("winmm.dll")] private static extern int midiOutLongMsg(IntPtr hMidiOut, IntPtr lpMidiOutHdr, int uSize);
        [DllImport("winmm.dll")] private static extern int midiOutUnprepareHeader(IntPtr hMidiOut, IntPtr lpMidiOutHdr, int uSize);

        private static UdpClient udp;
        private static string peerIp;
        private static int udpPort;
        private static IntPtr hMidiIn = IntPtr.Zero;
        private static IntPtr hMidiOut = IntPtr.Zero;
        private static MidiInProc inCallback;
        private static readonly object outLock = new object();
        private static string logPath;
        private static string statePath;
        private static long txCount = 0, rxCount = 0;

        private static void Log(string msg)
        {
            try { File.AppendAllText(logPath, "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg + Environment.NewLine); } catch { }
        }

        private static int FindMidiIn(string nameContains)
        {
            int n = midiInGetNumDevs();
            int sz = Marshal.SizeOf(typeof(MIDIINCAPS));
            for (int i = 0; i < n; i++)
            {
                MIDIINCAPS caps;
                if (midiInGetDevCaps(i, out caps, sz) == 0 && caps.szPname != null &&
                    caps.szPname.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0)
                    return i;
            }
            return -1;
        }

        private static int FindMidiOut(string nameContains)
        {
            int n = midiOutGetNumDevs();
            int sz = Marshal.SizeOf(typeof(MIDIOUTCAPS));
            for (int i = 0; i < n; i++)
            {
                MIDIOUTCAPS caps;
                if (midiOutGetDevCaps(i, out caps, sz) == 0 && caps.szPname != null &&
                    caps.szPname.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0)
                    return i;
            }
            return -1;
        }

        private static void OnMidiIn(IntPtr hIn, uint wMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2)
        {
            try
            {
                if (wMsg == MIM_LONGDATA)
                {
                    MIDIHDR hdr = (MIDIHDR)Marshal.PtrToStructure(dwParam1, typeof(MIDIHDR));
                    if (hdr.dwBytesRecorded > 0)
                    {
                        byte[] pkt = new byte[hdr.dwBytesRecorded + 1];
                        pkt[0] = 0x01; // SysEx packet
                        Marshal.Copy(hdr.lpData, pkt, 1, (int)hdr.dwBytesRecorded);
                        // Capture local FL transport state beacon (F0 7D 46 4C 31 <play> <rec> F7)
                        if (hdr.dwBytesRecorded >= 8 && pkt[1] == 0xF0 && pkt[2] == 0x7D && pkt[3] == 0x46 && pkt[4] == 0x4C && pkt[5] == 0x31)
                        {
                            try { File.WriteAllText(statePath, pkt[6] + "," + pkt[7] + "," + DateTimeOffset.UtcNow.ToUnixTimeSeconds()); } catch { }
                        }
                        udp.Send(pkt, pkt.Length, peerIp, udpPort);
                        txCount++;
                    }
                    // Re-queue buffer for next SysEx message
                    hdr.dwBytesRecorded = 0;
                    Marshal.StructureToPtr(hdr, dwParam1, false);
                    midiInAddBuffer(hIn, dwParam1, Marshal.SizeOf(typeof(MIDIHDR)));
                }
                else if (wMsg == MIM_DATA)
                {
                    uint msg = (uint)dwParam1.ToInt64();
                    byte[] pkt = new byte[5];
                    pkt[0] = 0x02; // Short MIDI message
                    pkt[1] = (byte)(msg & 0xFF);
                    pkt[2] = (byte)((msg >> 8) & 0xFF);
                    pkt[3] = (byte)((msg >> 16) & 0xFF);
                    pkt[4] = (byte)((msg >> 24) & 0xFF);
                    udp.Send(pkt, pkt.Length, peerIp, udpPort);
                    txCount++;
                }
            }
            catch { }
        }

        private static void SendSysExOut(byte[] data, int offset, int len)
        {
            lock (outLock)
            {
                if (hMidiOut == IntPtr.Zero || len <= 0) return;
                int hdrSize = Marshal.SizeOf(typeof(MIDIHDR));
                IntPtr pData = Marshal.AllocHGlobal(len);
                IntPtr pHdr = Marshal.AllocHGlobal(hdrSize);
                try
                {
                    Marshal.Copy(data, offset, pData, len);
                    MIDIHDR hdr = new MIDIHDR { lpData = pData, dwBufferLength = (uint)len, dwReserved = new IntPtr[4] };
                    Marshal.StructureToPtr(hdr, pHdr, false);
                    if (midiOutPrepareHeader(hMidiOut, pHdr, hdrSize) == 0)
                    {
                        midiOutLongMsg(hMidiOut, pHdr, hdrSize);
                        midiOutUnprepareHeader(hMidiOut, pHdr, hdrSize);
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(pHdr);
                    Marshal.FreeHGlobal(pData);
                }
            }
        }

        static void Main(string[] args)
        {
            peerIp = args.Length > 0 ? args[0] : "172.25.96.182";
            udpPort = args.Length > 1 ? int.Parse(args[1]) : 4786;
            logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "midi-bridge.log");
            statePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fl-transport.state");
            try { File.WriteAllText(logPath, ""); } catch { }
            Log("FLCoOp-MidiBridge starting -> peer=" + peerIp + ":" + udpPort);

            // Wait up to 60s for loopMIDI ports FLCoOp-OUT & FLCoOp-IN to appear
            int inIdx = -1, outIdx = -1;
            for (int i = 0; i < 60; i++)
            {
                inIdx = FindMidiIn("FLCoOp-OUT");
                outIdx = FindMidiOut("FLCoOp-IN");
                if (inIdx >= 0 && outIdx >= 0) break;
                Thread.Sleep(1000);
            }
            if (inIdx < 0 || outIdx < 0)
            {
                Log("ERROR: loopMIDI ports not found! FLCoOp-OUT=" + inIdx + " FLCoOp-IN=" + outIdx);
                return;
            }
            Log("Found MIDI ports: In(FLCoOp-OUT)=" + inIdx + ", Out(FLCoOp-IN)=" + outIdx);

            udp = new UdpClient();
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, udpPort));

            if (midiOutOpen(out hMidiOut, outIdx, IntPtr.Zero, IntPtr.Zero, 0) != 0)
            {
                Log("ERROR: midiOutOpen failed");
                return;
            }

            inCallback = new MidiInProc(OnMidiIn);
            if (midiInOpen(out hMidiIn, inIdx, inCallback, IntPtr.Zero, CALLBACK_FUNCTION) != 0)
            {
                Log("ERROR: midiInOpen failed");
                return;
            }

            int hdrSize = Marshal.SizeOf(typeof(MIDIHDR));
            for (int i = 0; i < NUM_BUFS; i++)
            {
                IntPtr pData = Marshal.AllocHGlobal(SYSEX_BUF_SIZE);
                IntPtr pHdr = Marshal.AllocHGlobal(hdrSize);
                MIDIHDR hdr = new MIDIHDR { lpData = pData, dwBufferLength = SYSEX_BUF_SIZE, dwReserved = new IntPtr[4] };
                Marshal.StructureToPtr(hdr, pHdr, false);
                midiInPrepareHeader(hMidiIn, pHdr, hdrSize);
                midiInAddBuffer(hMidiIn, pHdr, hdrSize);
            }
            midiInStart(hMidiIn);
            Log("LIVE! Bridging FLCoOp-OUT -> UDP " + peerIp + ":" + udpPort + " & UDP :" + udpPort + " -> FLCoOp-IN");

            IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
            while (true)
            {
                try
                {
                    byte[] pkt = udp.Receive(ref remote);
                    if (pkt.Length < 2) continue;
                    if (pkt[0] == 0x01)
                    {
                        SendSysExOut(pkt, 1, pkt.Length - 1);
                        rxCount++;
                    }
                    else if (pkt[0] == 0x02 && pkt.Length >= 5)
                    {
                        uint m = (uint)(pkt[1] | (pkt[2] << 8) | (pkt[3] << 16) | (pkt[4] << 24));
                        lock (outLock) { midiOutShortMsg(hMidiOut, m); }
                        rxCount++;
                    }
                    else if (pkt[0] == 0x09) // Health ping
                    {
                        byte[] pong = Encoding.ASCII.GetBytes("PONG tx=" + txCount + " rx=" + rxCount);
                        udp.Send(pong, pong.Length, remote);
                    }
                }
                catch { Thread.Sleep(10); }
            }
        }
    }
}
