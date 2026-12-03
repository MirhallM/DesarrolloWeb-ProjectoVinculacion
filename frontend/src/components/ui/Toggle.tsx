"use client";

interface ToggleProps {
  checked: boolean;
  onChange: (value: boolean) => void;
  label: string;
  onText?: string;
  offText?: string;
  disabled?: boolean;
}

/**
 * Interruptor accesible adaptado del diseño de Figma (`src/components/Toggle.tsx`).
 */
export function Toggle({
  checked,
  onChange,
  label,
  onText = "Sí",
  offText = "No",
  disabled = false,
}: ToggleProps) {
  return (
    <button
      type="button"
      role="switch"
      aria-checked={checked}
      aria-label={label}
      disabled={disabled}
      onClick={() => onChange(!checked)}
      className="inline-flex items-center gap-2.5 rounded-full text-xs font-semibold focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-brand disabled:cursor-not-allowed disabled:opacity-55"
    >
      <span
        className={`relative h-6 w-11 rounded-full transition-colors ${
          checked ? "bg-brand" : "bg-neutral-300"
        }`}
      >
        <span
          className={`absolute top-0.5 left-0.5 size-5 rounded-full bg-white shadow transition-transform ${
            checked ? "translate-x-5" : ""
          }`}
        />
      </span>
      <span className={`w-6 ${checked ? "text-brand-dark" : "text-muted"}`}>
        {checked ? onText : offText}
      </span>
    </button>
  );
}
