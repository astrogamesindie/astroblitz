// AstroCrawler - gameplay analytics events (Firebase Analytics).
//
// The game calls GameAnalytics.Log at the moments that answer the design
// questions of the satisfaction audit: where runs end, how long they take,
// what credits are spent on, which ads are watched and which offers are seen.
//
// The Firebase Analytics SDK is NOT part of the project yet (only Firebase App).
// Until it is imported and the scripting define ASTRO_FIREBASE_ANALYTICS is
// added (Player Settings > Scripting Define Symbols, Android and iOS), every
// call is a no-op on devices. In the editor, events are printed to the
// console with the prefix [AstroCrawler/Analytics] so they can be checked in
// Play Mode.
//
// Events wait in a small queue until Firebase finishes initializing
// (FirebaseBootstrap.IsReady). The balance bot (StageProgress.readOnly) and
// debug runs (DebugMode) never send anything.

using System.Collections.Generic;
using System.Globalization;
using System.Text;

using UnityEngine;

namespace AstroCrawler
{
    public static class GameAnalytics
    {
        /// <summary>One event parameter. Values are int, long, double or string.</summary>
        public struct Param
        {
            public readonly string name;
            public readonly object value;

            public Param(string name, object value)
            {
                this.name = name;
                this.value = value;
            }
        }

        public static Param P(string name, int value) { return new Param(name, value); }
        public static Param P(string name, long value) { return new Param(name, value); }
        public static Param P(string name, float value) { return new Param(name, (double)value); }
        public static Param P(string name, bool value) { return new Param(name, value ? 1 : 0); }
        public static Param P(string name, string value) { return new Param(name, value ?? ""); }

        // Firebase keeps at most 500 distinct event names and 25 parameters per
        // event; names up to 40 characters, string values up to 100.
        private const int MaxQueued = 64;

        private struct Pending
        {
            public string name;
            public Param[] parameters;
        }

        private static readonly Queue<Pending> queue = new Queue<Pending>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession()
        {
            queue.Clear();
        }

        /// <summary>Logs a gameplay event (snake_case name, at most 25 parameters).</summary>
        public static void Log(string name, params Param[] parameters)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (StageProgress.readOnly || DebugMode.Enabled) return;
            parameters = parameters ?? new Param[0];

#if UNITY_EDITOR
            Debug.Log("[AstroCrawler/Analytics] " + Describe(name, parameters));
#elif ASTRO_FIREBASE_ANALYTICS && (UNITY_ANDROID || UNITY_IOS)
            if (!FirebaseBootstrap.IsReady)
            {
                if (queue.Count >= MaxQueued) queue.Dequeue();
                queue.Enqueue(new Pending { name = name, parameters = parameters });
                return;
            }
            Flush();
            Send(name, parameters);
#endif
        }

        /// <summary>Sends what waited for Firebase. Called again on every Log once ready.</summary>
        public static void Flush()
        {
#if !UNITY_EDITOR && ASTRO_FIREBASE_ANALYTICS && (UNITY_ANDROID || UNITY_IOS)
            if (!FirebaseBootstrap.IsReady) return;
            while (queue.Count > 0)
            {
                var pending = queue.Dequeue();
                Send(pending.name, pending.parameters);
            }
#endif
        }

#if !UNITY_EDITOR && ASTRO_FIREBASE_ANALYTICS && (UNITY_ANDROID || UNITY_IOS)
        private static void Send(string name, Param[] parameters)
        {
            try
            {
                var converted = new Firebase.Analytics.Parameter[parameters.Length];
                for (var i = 0; i < parameters.Length; i++)
                {
                    var p = parameters[i];
                    if (p.value is int) converted[i] = new Firebase.Analytics.Parameter(p.name, (long)(int)p.value);
                    else if (p.value is long) converted[i] = new Firebase.Analytics.Parameter(p.name, (long)p.value);
                    else if (p.value is double) converted[i] = new Firebase.Analytics.Parameter(p.name, (double)p.value);
                    else converted[i] = new Firebase.Analytics.Parameter(p.name, Clip(p.value as string));
                }
                Firebase.Analytics.FirebaseAnalytics.LogEvent(name, converted);
            }
            catch (System.Exception error)
            {
                Debug.LogWarning("[AstroCrawler/Analytics] " + name + " not sent: " + error.Message);
            }
        }

        private static string Clip(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Length <= 100 ? value : value.Substring(0, 100);
        }
#endif

        private static string Describe(string name, Param[] parameters)
        {
            var text = new StringBuilder(name);
            for (var i = 0; i < parameters.Length; i++)
            {
                text.Append(i == 0 ? " { " : ", ");
                text.Append(parameters[i].name).Append('=');
                var value = parameters[i].value;
                text.Append(value is double
                    ? ((double)value).ToString("0.##", CultureInfo.InvariantCulture)
                    : System.Convert.ToString(value, CultureInfo.InvariantCulture));
            }
            if (parameters.Length > 0) text.Append(" }");
            return text.ToString();
        }

        // ------------------------------------------------------------------
        // Shared helpers
        // ------------------------------------------------------------------

        /// <summary>"campaign", "endless" or "squadron".</summary>
        public static string ModeName(RunMode mode)
        {
            switch (mode)
            {
                case RunMode.Endless: return "endless";
                case RunMode.Squadron: return "squadron";
                default: return "campaign";
            }
        }
    }
}
