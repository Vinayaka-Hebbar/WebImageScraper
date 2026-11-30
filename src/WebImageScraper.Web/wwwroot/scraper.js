export function getOrigin() {
  return globalThis.location.origin;
}

export async function copyText(text) {
  if (globalThis.navigator?.clipboard?.writeText) {
    await globalThis.navigator.clipboard.writeText(text);
  }
}

export function triggerDownload(url, fileName) {
  const link = document.createElement("a");
  link.href = url;
  link.download = fileName || "image";
  document.body.appendChild(link);
  link.click();
  link.remove();
}

export async function downloadZip(payloadJson) {
  const response = await fetch("/api/download-zip", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: payloadJson
  });

  if (!response.ok) {
    throw new Error(`Zip download failed (${response.status})`);
  }

  const blob = await response.blob();
  const objectUrl = URL.createObjectURL(blob);
  try {
    triggerDownload(objectUrl, "scraped-images.zip");
  } finally {
    setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
  }
}
