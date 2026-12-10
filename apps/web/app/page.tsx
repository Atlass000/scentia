import Link from 'next/link';

export default function Home() {
  return (
    <main className="mx-auto flex min-h-screen max-w-2xl flex-col items-center justify-center gap-4 p-8 text-center">
      <h1 className="text-4xl font-semibold tracking-tight">Scentia</h1>
      <p className="text-stone-600">Find perfumes by the notes you love. Coming soon.</p>
      <div className="flex gap-3">
        <Link href="/login" className="rounded-md bg-stone-900 px-4 py-2 text-white">Sign in</Link>
        <Link href="/register" className="rounded-md border border-stone-300 px-4 py-2">Create account</Link>
      </div>
    </main>
  );
}
