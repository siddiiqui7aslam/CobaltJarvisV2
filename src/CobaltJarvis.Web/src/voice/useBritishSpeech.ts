import { useCallback, useState } from "react";
import { fetchNeuralTtsAudio } from "../services/jarvisApi";

function stripMarkdownForSpeech(text: string): string {
  return text
    .replace(/\*\*(.*?)\*\*/g, "$1")
    .replace(/[`#*_]/g, "")
    .replace(/\n+/g, ". ")
    .trim();
}

function selectBritishMaleVoice(): SpeechSynthesisVoice | null {
  const voices = window.speechSynthesis.getVoices();
  const preferredPatterns = [
    /ryan.*united kingdom/i,
    /george.*united kingdom/i,
    /daniel.*en-gb/i,
    /google uk english male/i,
    /male.*en-gb/i,
    /en-gb/i,
  ];

  for (const pattern of preferredPatterns) {
    const match = voices.find((v) => pattern.test(`${v.name} ${v.lang}`));
    if (match) return match;
  }
  return null;
}

export function useBritishSpeech() {
  const [isSpeaking, setIsSpeaking] = useState(false);

  const playBlob = useCallback((blob: Blob): Promise<void> => {
    return new Promise((resolve) => {
      const url = URL.createObjectURL(blob);
      const audio = new Audio(url);
      setIsSpeaking(true);

      const cleanup = () => {
        URL.revokeObjectURL(url);
        setIsSpeaking(false);
        resolve();
      };

      audio.onended = cleanup;
      audio.onerror = cleanup;
      void audio.play().catch(cleanup);
    });
  }, []);

  const speakWithBrowser = useCallback((text: string): Promise<void> => {
    return new Promise((resolve) => {
      if (!("speechSynthesis" in window)) {
        resolve();
        return;
      }

      window.speechSynthesis.cancel();
      const utterance = new SpeechSynthesisUtterance(stripMarkdownForSpeech(text));
      const voice = selectBritishMaleVoice();
      if (voice) utterance.voice = voice;
      utterance.lang = "en-GB";
      utterance.rate = 0.98;
      utterance.pitch = 0.92;

      setIsSpeaking(true);
      utterance.onend = () => {
        setIsSpeaking(false);
        resolve();
      };
      utterance.onerror = () => {
        setIsSpeaking(false);
        resolve();
      };
      window.speechSynthesis.speak(utterance);
    });
  }, []);

  const speakResponse = useCallback(
    async (text: string, audioBase64?: string | null, audioContentType?: string | null) => {
      if (audioBase64 && audioContentType) {
        const binary = atob(audioBase64);
        const bytes = new Uint8Array(binary.length);
        for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
        await playBlob(new Blob([bytes], { type: audioContentType }));
        return;
      }

      const backendBlob = await fetchNeuralTtsAudio(text).catch(() => null);
      if (backendBlob) {
        await playBlob(backendBlob);
        return;
      }

      await speakWithBrowser(text);
    },
    [playBlob, speakWithBrowser]
  );

  return { isSpeaking, speakResponse };
}