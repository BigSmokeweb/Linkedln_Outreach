import type { LeadInput } from "./types";

export function previewCsv(rows: LeadInput[]) {
  const fields = [
    "name",
    "title",
    "company",
    "city",
    "linkedInUrl",
    "email",
    "evidence",
    "source",
  ] as const;
  const cell = (value: string) => {
    if (/^[\s]*[=+@\-\t\r]/.test(value)) value = "'" + value;
    return '"' + value.replace(/"/g, '""') + '"';
  };
  return (
    "\uFEFF" +
    [
      fields.map(cell).join(","),
      ...rows.map((row) => fields.map((key) => cell(row[key] || "")).join(",")),
    ].join("\r\n")
  );
}

export async function prepareScreenshot(
  file: File,
): Promise<{ mimeType: string; data: string; name: string; preview: string }> {
  if (
    !["image/png", "image/jpeg", "image/webp"].includes(file.type) ||
    file.size > 12_000_000
  )
    throw new Error(
      "Choose a PNG, JPEG or WebP screenshot smaller than 12 MB.",
    );
  const bitmap = await createImageBitmap(file).catch(() => {
    throw new Error(
      "This image could not be opened. Try a different screenshot.",
    );
  });
  try {
    if (
      !bitmap.width ||
      !bitmap.height ||
      bitmap.width * bitmap.height > 32_000_000
    )
      throw new Error(
        "This screenshot is too large. Crop it to the people you want to import.",
      );
    const scale = Math.min(1, 3200 / Math.max(bitmap.width, bitmap.height));
    const canvas = document.createElement("canvas");
    canvas.width = Math.max(1, Math.round(bitmap.width * scale));
    canvas.height = Math.max(1, Math.round(bitmap.height * scale));
    const context = canvas.getContext("2d");
    if (!context)
      throw new Error("Your browser could not prepare the screenshot.");
    context.fillStyle = "white";
    context.fillRect(0, 0, canvas.width, canvas.height);
    context.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
    let preview = canvas.toDataURL("image/jpeg", 0.92);
    for (const quality of [0.8, 0.65, 0.5]) {
      if (preview.split(",")[1].length <= 1_600_000) break;
      preview = canvas.toDataURL("image/jpeg", quality);
    }
    const data = preview.split(",")[1];
    if (data.length > 1_600_000)
      throw new Error("Crop this screenshot to fewer people, then try again.");
    return {
      mimeType: "image/jpeg",
      data,
      name: file.name || "Pasted screenshot",
      preview,
    };
  } finally {
    bitmap.close();
  }
}
