export function Marca({ grande }: { grande?: boolean }) {
  return (
    <div className="flex items-center gap-2">
      <span
        className={`grid place-items-center rounded-lg bg-gradient-to-br from-laranja to-roxo font-black text-black ${grande ? "h-12 w-12 text-2xl" : "h-8 w-8 text-base"}`}
        aria-hidden
      >
        ⛔
      </span>
      <span className={`font-bold tracking-tight ${grande ? "text-2xl" : "text-lg"}`}>
        proibido-<span className="text-laranja">ENTRADA</span>
      </span>
    </div>
  );
}
