const BASE_URL = import.meta.env.VITE_ORCHESTRATOR_URL || "https://localhost:7003";

export interface ApiEnvelope<T> {
  success: boolean;
  data: T | null;
  errorCode?: string | null;
  message?: string | null;
}

export interface ChatResponseDto {
  sessionId: string;
  reply: string;
  timestampUtc: string;
}

export interface VoiceCommandResponseDto {
  sessionId: string;
  transcript: string;
  reply: string;
  audioBase64: string | null;
  audioContentType: string | null;
  timestampUtc: string;
}

export async function sendChatMessage(
  message: string,
  sessionId: string | null
): Promise<ChatResponseDto> {
  const res = await fetch(`${BASE_URL}/api/chat`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ message, sessionId }),
  });

  const payload = (await res.json()) as ApiEnvelope<ChatResponseDto>;
  if (!res.ok || !payload.success || !payload.data) {
    throw new Error(payload.message || `Request failed (${res.status})`);
  }
  return payload.data;
}

export async function sendVoiceCommand(
  audioBlob: Blob,
  sessionId: string | null
): Promise<VoiceCommandResponseDto> {
  const form = new FormData();
  form.append("audio", audioBlob, "command.webm");
  if (sessionId) form.append("sessionId", sessionId);

  const res = await fetch(`${BASE_URL}/api/voice/command`, {
    method: "POST",
    body: form,
  });

  const payload = (await res.json()) as ApiEnvelope<VoiceCommandResponseDto>;
  if (!res.ok || !payload.success || !payload.data) {
    throw new Error(payload.message || `Voice command failed (${res.status})`);
  }
  return payload.data;
}

export async function fetchNeuralTtsAudio(text: string): Promise<Blob | null> {
  const res = await fetch(`${BASE_URL}/api/voice/speak`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ text }),
  });

  if (res.status === 204 || !res.ok) return null;
  return await res.blob();
}