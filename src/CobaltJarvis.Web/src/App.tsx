import { type FormEvent, useCallback, useEffect, useRef, useState } from "react";
import { Mic, MicOff, Send, ShieldCheck, Square, Volume2, VolumeX } from "lucide-react";
import { sendChatMessage, sendVoiceCommand } from "./services/jarvisApi";
import { useAudioRecorder } from "./voice/useAudioRecorder";
import { useBritishSpeech } from "./voice/useBritishSpeech";
import "./App.css";

interface MessageItem {
  id: string;
  role: "staff" | "jarvis";
  text: string;
  timestamp: string;
}

type OrbState = "idle" | "listening" | "thinking" | "speaking";

export default function App() {
  const [sessionId, setSessionId] = useState<string | null>(null);
  const [input, setInput] = useState("");
  const [messages, setMessages] = useState<MessageItem[]>([
    {
      id: "welcome",
      role: "jarvis",
      text: "Good day, Sir. COBALT JARVIS is online and ready to assist with membership, rooms, bookings, payments, and POS operations.",
      timestamp: new Date().toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" }),
    },
  ]);
  const [isThinking, setIsThinking] = useState(false);
  const [voiceEnabled, setVoiceEnabled] = useState(true);
  const [statusNote, setStatusNote] = useState("Ready");

  const { isRecording, recordCommand, stopRecording } = useAudioRecorder();
  const { isSpeaking, speakResponse } = useBritishSpeech();
  const endRef = useRef<HTMLDivElement | null>(null);
  const busyRef = useRef(false);

  const appendMessage = useCallback((role: "staff" | "jarvis", text: string) => {
    setMessages((prev) => [
      ...prev,
      {
        id: crypto.randomUUID(),
        role,
        text,
        timestamp: new Date().toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" }),
      },
    ]);
  }, []);

  useEffect(() => {
    endRef.current?.scrollIntoView({ behavior: "smooth" });
  }, [messages, isThinking]);

  const handleVoiceCapture = useCallback(async () => {
    if (busyRef.current) return;
    busyRef.current = true;

    try {
      setStatusNote("Listening for your command, Sir...");
      const audioBlob = await recordCommand();

      setIsThinking(true);
      setStatusNote("Transcribing & consulting Cobalt...");

      const result = await sendVoiceCommand(audioBlob, sessionId);
      setSessionId(result.sessionId);
      appendMessage("staff", result.transcript);
      appendMessage("jarvis", result.reply);
      setIsThinking(false);

      if (voiceEnabled) {
        setStatusNote("Speaking...");
        await speakResponse(result.reply, result.audioBase64, result.audioContentType);
      }
      setStatusNote("Ready");
    } catch (err) {
      setIsThinking(false);
      const msg = err instanceof Error ? err.message : "Voice pipeline error.";
      appendMessage("jarvis", `My apologies, Sir. ${msg}`);
      setStatusNote("Ready");
    } finally {
      busyRef.current = false;
    }
  }, [appendMessage, recordCommand, sessionId, speakResponse, voiceEnabled]);

  const submitText = useCallback(
    async (text: string) => {
      const trimmed = text.trim();
      if (!trimmed || busyRef.current) return;

      busyRef.current = true;
      setInput("");
      appendMessage("staff", trimmed);
      setIsThinking(true);
      setStatusNote("Consulting Cobalt via MCP...");

      try {
        const res = await sendChatMessage(trimmed, sessionId);
        setSessionId(res.sessionId);
        appendMessage("jarvis", res.reply);
        setIsThinking(false);

        if (voiceEnabled) {
          setStatusNote("Speaking...");
          await speakResponse(res.reply);
        }
        setStatusNote("Ready");
      } catch (err) {
        setIsThinking(false);
        const msg = err instanceof Error ? err.message : "Connection failed.";
        appendMessage("jarvis", `My apologies, Sir. ${msg}`);
        setStatusNote("Ready");
      } finally {
        busyRef.current = false;
      }
    },
    [appendMessage, sessionId, speakResponse, voiceEnabled]
  );

  const handleFormSubmit = (e: FormEvent) => {
    e.preventDefault();
    void submitText(input);
  };

  const orbState: OrbState = isRecording
    ? "listening"
    : isThinking
      ? "thinking"
      : isSpeaking
        ? "speaking"
        : "idle";

  return (
    <div className="jarvis-shell">
      <header className="jarvis-header">
        <div className="brand">
          <ShieldCheck size={20} />
          <div>
            <h1>COBALT JARVIS 2.0</h1>
            <span>Enterprise ERP Assistant • MCP Gatekeeper Active</span>
          </div>
        </div>

        <div className="header-controls">
          <button
            className={`pill-btn ${voiceEnabled ? "active" : ""}`}
            onClick={() => setVoiceEnabled((v) => !v)}
          >
            {voiceEnabled ? <Volume2 size={15} /> : <VolumeX size={15} />}
            {voiceEnabled ? "Voice On" : "Muted"}
          </button>
        </div>
      </header>

      <section className="orb-stage">
        <button
          className={`jarvis-orb ${orbState}`}
          onClick={() => (isRecording ? stopRecording() : void handleVoiceCapture())}
          aria-label={isRecording ? "Stop listening" : "Speak to Jarvis"}
        >
          {isRecording ? <Square size={26} /> : <Mic size={28} />}
        </button>
        <p className="orb-status">{statusNote}</p>
      </section>

      <main className="transcript-pane">
        {messages.map((m) => (
          <div key={m.id} className={`bubble ${m.role}`}>
            <div className="bubble-meta">
              <strong>{m.role === "jarvis" ? "JARVIS" : "Staff"}</strong>
              <span>{m.timestamp}</span>
            </div>
            <div className="bubble-text">{m.text}</div>
          </div>
        ))}
        {isThinking && (
          <div className="bubble jarvis thinking-bubble">
            <em>JARVIS is checking Cobalt records, Sir...</em>
          </div>
        )}
        <div ref={endRef} />
      </main>

      <footer className="composer-bar">
        <div className="quick-actions">
          <button type="button" onClick={() => void submitText("Yes, please proceed, Jarvis.")}>
            Confirm Action
          </button>
          <button type="button" onClick={() => void submitText("Cancel that request, Jarvis.")}>
            Decline
          </button>
          <button type="button" onClick={() => void submitText("List all active rooms.")}>
            List Rooms
          </button>
        </div>

        <form className="composer-form" onSubmit={handleFormSubmit}>
          <input
            type="text"
            placeholder="Ask JARVIS anything, or click the microphone to speak..."
            value={input}
            onChange={(e) => setInput(e.target.value)}
            disabled={isThinking || isRecording}
          />
          <button
            type="button"
            className={`icon-btn ${isRecording ? "danger" : ""}`}
            onClick={() => (isRecording ? stopRecording() : void handleVoiceCapture())}
            title="Voice command (Whisper)"
          >
            {isRecording ? <MicOff size={18} /> : <Mic size={18} />}
          </button>
          <button type="submit" className="icon-btn primary" disabled={isThinking || !input.trim()}>
            <Send size={18} />
          </button>
        </form>
      </footer>
    </div>
  );
}