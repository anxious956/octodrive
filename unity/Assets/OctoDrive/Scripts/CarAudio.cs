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
