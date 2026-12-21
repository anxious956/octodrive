// Plays the car's sounds (CarSynth) through an AudioSource: Unity hands this component the output buffer on its
// audio thread, and the synth writes over it sample by sample.
using UnityEngine;

namespace OctoDrive
{
    [RequireComponent(typeof(AudioSource))]
    public class CarAudio : MonoBehaviour
    {
        public CarSynth synth;

        void Awake()
        {
            int rate = AudioSettings.outputSampleRate;
            synth = new CarSynth(rate);
            // The recorded V8 when Tools/engine_sound.py has made it (Assets/Sounds is not in git), else the
            // engine made in code.
            synth.recorded = EngineGrains.Load(System.IO.Path.Combine(Application.dataPath, "Sounds", "Engine"), rate);
            Debug.Log(synth.recorded != null ? $"OctoDrive: engine sound recorded ({synth.recorded.MinRpm:0}-{synth.recorded.MaxRpm:0} rpm)" : "OctoDrive: engine sound made in code (no Assets/Sounds/Engine)");
            var src = GetComponent<AudioSource>();
            // A silent loop only to keep the source playing; the filter below replaces what it plays.
            src.clip = AudioClip.Create("Car sounds", 1024, 1, rate, false);
            src.loop = true; src.spatialBlend = 0f; src.playOnAwake = false;
            src.Play();
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            var s = synth;
            if (s != null) s.Render(data, channels);
        }
    }
}
