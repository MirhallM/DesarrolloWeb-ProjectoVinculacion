"use client";

import { useEffect } from "react";
import { CheckCircle, LogOut } from "@/components/ui/Icons";

export interface AuthSuccessModalProps {
  kind: "login" | "register" | "logout";
  email?: string;
  onContinue: () => void;
}

/**
 * Modal breve de confirmación tras iniciar sesión, crear una cuenta o cerrar sesión,
 * mostrado antes de continuar o recargar la página.
 */
export function AuthSuccessModal({
  kind,
  email,
  onContinue,
}: AuthSuccessModalProps) {
  const isRegister = kind === "register";
  const isLogout = kind === "logout";

  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === "Escape") {
        onContinue();
      }
    };

    document.addEventListener("keydown", onKeyDown);
    return () => document.removeEventListener("keydown", onKeyDown);
  }, [onContinue]);

  const title = isLogout
    ? "Sesión cerrada"
    : isRegister
      ? "¡Cuenta creada con éxito!"
      : "¡Inicio de sesión exitoso!";

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-ink/35 p-4 backdrop-blur-[2px]"
      onClick={onContinue}
    >
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby="auth-success-title"
        onClick={(e) => e.stopPropagation()}
        className="w-full max-w-sm rounded-3xl bg-white p-6 shadow-2xl ring-1 ring-black/5"
      >
        <div className="flex items-start gap-3.5">
          <div className="grid size-10 shrink-0 place-items-center rounded-full bg-brand-50 text-brand-dark">
            {isLogout ? (
              <LogOut className="size-5" />
            ) : (
              <CheckCircle className="size-5" />
            )}
          </div>
          <div className="min-w-0">
            <h2
              id="auth-success-title"
              className="text-base font-extrabold text-ink"
            >
              {title}
            </h2>
            <p className="mt-1 text-sm leading-relaxed text-ink-soft">
              {isLogout ? (
                "Has cerrado tu sesión correctamente, la pagina se refrescara en breve."
              ) : isRegister ? (
                <>
                  Tu cuenta{" "}
                  <span className="font-semibold break-all text-ink">
                    {email}
                  </span>{" "}
                  fue registrada y tu sesión ya está activa.
                </>
              ) : (
                <>
                  Bienvenido de nuevo,{" "}
                  <span className="font-semibold break-all text-ink">
                    {email}
                  </span>
                  . Ya puedes acceder a tus productos favoritos.
                </>
              )}
            </p>
          </div>
        </div>

        <div className="mt-5 flex justify-end">
          <button
            type="button"
            autoFocus
            onClick={onContinue}
            className="h-10 rounded-xl bg-brand px-5 text-sm font-bold text-white transition hover:bg-brand-dark focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-brand"
          >
            {isLogout ? "Aceptar" : "Continuar"}
          </button>
        </div>
      </div>
    </div>
  );
}
