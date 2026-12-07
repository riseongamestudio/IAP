using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace RiseOn.Iap {
    /// <summary>System-style feedback owned by one fake payment sheet, outside the game's audio and vibration settings.</summary>
    internal sealed class IapStoreFeedback : IDisposable {
        internal enum Cue { Tap, Success, Error }

        private const int SampleRate = 24000;
        private readonly bool apple;
        private readonly AudioSource source;
        private readonly AudioClip[] clips;
        private readonly AndroidJavaObject android;
        private readonly IntPtr statusMethod, playMethod, prepareMethod, closeMethod;
        private readonly jvalue[] playArgs = new jvalue[1];
#if UNITY_IOS && !UNITY_EDITOR
        private readonly IntPtr ios;
#endif

        internal IapStoreFeedback(GameObject host, bool apple) {
            this.apple = apple;
            var mobile = !Application.isEditor && Application.platform is RuntimePlatform.Android or RuntimePlatform.IPhonePlayer;
            var paths = mobile ? new string[3] : null;
            if (!mobile) {
                clips = new AudioClip[3];
                source = host.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.ignoreListenerVolume = true;
                source.ignoreListenerPause = true;
                source.spatialBlend = 0;
                source.bypassEffects = true;
                source.bypassListenerEffects = true;
                source.bypassReverbZones = true;
            }
            for (var i = 0; i < 3; i++) {
                var samples = Synthesize(apple, (Cue)i);
                var name = $"Iap{(apple ? "Apple" : "Play")}{(Cue)i}";
                if (mobile) {
                    paths[i] = Path.Combine(Application.temporaryCachePath, name + ".wav");
                    WriteWave(paths[i], samples);
                } else {
                    clips[i] = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
                    clips[i].SetData(samples, 0);
                }
            }
            if (!Application.isEditor && Application.platform is RuntimePlatform.Android) {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                android = new AndroidJavaObject("com.riseon.iap.StoreFeedback", activity, paths);
                var type = android.GetRawClass();
                statusMethod = AndroidJNI.GetMethodID(type, "status", "()I");
                playMethod = AndroidJNI.GetMethodID(type, "play", "(I)V");
                prepareMethod = AndroidJNI.GetMethodID(type, "prepare", "()V");
                closeMethod = AndroidJNI.GetMethodID(type, "close", "()V");
            }
#if UNITY_IOS && !UNITY_EDITOR
            if (Application.platform is RuntimePlatform.IPhonePlayer) {
                ios = RiseOnIapFeedbackCreate(paths[1], paths[2]);
                if (ios == IntPtr.Zero) throw new InvalidOperationException("IAP fake store could not load its system sounds.");
            }
#endif

            // Original additive tones with short attack/release envelopes; no vendor recordings or sound IDs.
            static float[] Synthesize(bool apple, Cue cue) {
                var duration = cue is Cue.Tap ? .025f : cue is Cue.Success ? .30f : .24f;
                var samples = new float[(int)(SampleRate * duration)];
                for (var i = 0; i < samples.Length; i++) {
                    var time = (float)i / SampleRate;
                    var frequency = cue switch {
                        Cue.Tap => 1200f,
                        Cue.Success => time < .09f ? apple ? 880f : 660f : apple ? 1320f : 990f,
                        _ => time < .09f ? apple ? 330f : 294f : apple ? 247f : 220f
                    };
                    var local = cue is Cue.Tap || time < .09f ? time : time - .09f;
                    var remaining = cue is Cue.Tap || time >= .09f ? duration - time : .09f - time;
                    var envelope = Mathf.Min(1, local / .004f) * Mathf.Min(1, remaining / .012f) * Mathf.Exp(-local * 12);
                    samples[i] = .24f * envelope * (Mathf.Sin(2 * Mathf.PI * frequency * local) + .18f * Mathf.Sin(4 * Mathf.PI * frequency * local));
                }
                return samples;
            }

            static void WriteWave(string path, float[] samples) {
                using var writer = new BinaryWriter(File.Create(path));
                writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + samples.Length * 2);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(SampleRate);
                writer.Write(SampleRate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                writer.Write(samples.Length * 2);
                foreach (var sample in samples) writer.Write((short)(sample * short.MaxValue));
            }
        }

        internal bool Ready {
            get {
                if (android == null) return true;
                var status = AndroidJNI.CallIntMethod(android.GetRawObject(), statusMethod, Array.Empty<jvalue>());
                if (status < 0) throw new InvalidOperationException("IAP fake store could not load its system sounds. See Android logcat.");
                return status > 0;
            }
        }

        internal void Prepare() {
            if (android != null) AndroidJNI.CallVoidMethod(android.GetRawObject(), prepareMethod, Array.Empty<jvalue>());
#if UNITY_IOS && !UNITY_EDITOR
            if (ios != IntPtr.Zero) RiseOnIapFeedbackPrepare(ios);
#endif
        }

        internal void Play(Cue cue) {
            if (apple && cue is Cue.Tap) return;
            if (android != null) {
                playArgs[0].i = (int)cue;
                AndroidJNI.CallVoidMethod(android.GetRawObject(), playMethod, playArgs);
                return;
            }
#if UNITY_IOS && !UNITY_EDITOR
            if (ios != IntPtr.Zero) {
                RiseOnIapFeedbackPlay(ios, (int)cue);
                return;
            }
#endif
            source.clip = clips[(int)cue];
            source.Play();
        }

        public void Dispose() {
            if (android != null) {
                AndroidJNI.CallVoidMethod(android.GetRawObject(), closeMethod, Array.Empty<jvalue>());
                android.Dispose();
            }
#if UNITY_IOS && !UNITY_EDITOR
            if (ios != IntPtr.Zero) RiseOnIapFeedbackRelease(ios);
#endif
            if (clips != null) foreach (var clip in clips) UnityEngine.Object.Destroy(clip);
            if (source) UnityEngine.Object.Destroy(source);
        }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern IntPtr RiseOnIapFeedbackCreate(string success, string error);
        [DllImport("__Internal")] private static extern void RiseOnIapFeedbackPrepare(IntPtr context);
        [DllImport("__Internal")] private static extern void RiseOnIapFeedbackPlay(IntPtr context, int cue);
        [DllImport("__Internal")] private static extern void RiseOnIapFeedbackRelease(IntPtr context);
#endif
    }
}