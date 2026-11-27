import { useCallback, useRef, useState } from "react";

export function useAudioRecorder() {
  const [isRecording, setIsRecording] = useState(false);
  const recorderRef = useRef<MediaRecorder | null>(null);
  const streamRef = useRef<MediaStream | null>(null);
  const audioCtxRef = useRef<AudioContext | null>(null);
  const rafRef = useRef<number | null>(null);

  const stopRecording = useCallback(() => {
    if (rafRef.current !== null) {
      cancelAnimationFrame(rafRef.current);
      rafRef.current = null;
    }
    if (recorderRef.current && recorderRef.current.state !== "inactive") {
      recorderRef.current.stop();
    }
  }, []);

  const recordCommand = useCallback(
    (maxDurationMs = 12000, silenceStopMs = 1600): Promise<Blob> => {
      return new Promise(async (resolve, reject) => {
        try {
          const stream = await navigator.mediaDevices.getUserMedia({ audio: true });
          streamRef.current = stream;

          const mimeType = MediaRecorder.isTypeSupported("audio/webm;codecs=opus")
            ? "audio/webm;codecs=opus"
            : "audio/webm";

          const recorder = new MediaRecorder(stream, { mimeType });
          recorderRef.current = recorder;

          const chunks: BlobPart[] = [];
          recorder.ondataavailable = (e) => {
            if (e.data.size > 0) chunks.push(e.data);
          };

          recorder.onstop = () => {
            setIsRecording(false);
            stream.getTracks().forEach((t) => t.stop());
            void audioCtxRef.current?.close();
            audioCtxRef.current = null;
            resolve(new Blob(chunks, { type: "audio/webm" }));
          };

          recorder.onerror = () => {
            setIsRecording(false);
            reject(new Error("Microphone recording failed."));
          };

          // Silence detection via Web Audio AnalyserNode
          const audioCtx = new AudioContext();
          audioCtxRef.current = audioCtx;
          const source = audioCtx.createMediaStreamSource(stream);
          const analyser = audioCtx.createAnalyser();
          analyser.fftSize = 1024;
          source.connect(analyser);

          const data = new Uint8Array(analyser.fftSize);
          let hasSpoken = false;
          let silenceStart = performance.now();
          const recordStart = performance.now();

          const monitorSilence = () => {
            if (recorder.state !== "recording") return;
            analyser.getByteTimeDomainData(data);

            let sumSq = 0;
            for (let i = 0; i < data.length; i++) {
              const norm = (data[i] - 128) / 128;
              sumSq += norm * norm;
            }
            const rms = Math.sqrt(sumSq / data.length);
            const now = performance.now();

            if (rms > 0.025) {
              hasSpoken = true;
              silenceStart = now;
            } else if (hasSpoken && now - silenceStart > silenceStopMs) {
              stopRecording();
              return;
            }

            if (now - recordStart > maxDurationMs) {
              stopRecording();
              return;
            }

            rafRef.current = requestAnimationFrame(monitorSilence);
          };

          setIsRecording(true);
          recorder.start(200);
          rafRef.current = requestAnimationFrame(monitorSilence);
        } catch (err) {
          setIsRecording(false);
          reject(err);
        }
      });
    },
    [stopRecording]
  );

  return { isRecording, recordCommand, stopRecording };
}