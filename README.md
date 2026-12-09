# OctoDrive

A driving simulator in the browser where you train your own self-driving AI.

## Run it

```
npm install
npm run dev
```

Then open http://localhost:5173.

## Teach an AI to drive

1. **Collect data.** Press **Collect automatically**. The rule-based autopilot drives faster than
   real time and records 20,000 camera images with its steering and acceleration. Press **Save**;
   the file goes to `data/octodrive-<date>.npz` (about 130 MB).
2. **Train.**
   - In Colab: upload the `.npz` file to a Google Drive folder called `octodrive`, open
     `notebooks/train_driver.ipynb`, pick a GPU runtime and run all cells. It downloads `driver.onnx`.
   - On this computer: `python train/train_driver.py` (reads `data/*.npz`, writes `driver.onnx`).
3. **Drive.** Press **Load model…** and choose `driver.onnx`, then choose **AI model** as the driver.
   **Test AI** runs it for five simulated minutes and reports crashes, lane exits and red lights run.
   A model saved as `public/models/driver.onnx` is loaded automatically at start-up.

You can also record your own driving: press **Record**, drive, then **Save**.

## Where things are

| Path | What it is |
|---|---|
| `src/city.ts` | Roads, buildings, traffic lights |
| `src/vehicle.ts` | The car and how it moves |
| `src/traffic.ts` | The other cars |
| `src/autopilot.ts` | The rule-based driver the AI copies |
| `src/pilot.ts` | Chooses who drives: you, the autopilot or the AI |
| `src/recorder.ts` | The AI's camera and the dataset file |
| `src/ai.ts` | Runs a trained model in the browser |
| `train/train_driver.py` | The training code |
| `notebooks/train_driver.ipynb` | The same code as a Colab notebook, built by `python tools/make_notebook.py` |

## Current limits

- The autopilot and the AI drive straight along a lane. They do not turn at junctions or change lanes.
- There are no pedestrians, no curves, and the weather is always clear.
