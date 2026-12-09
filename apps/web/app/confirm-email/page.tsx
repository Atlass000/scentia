'use client';

import Link from 'next/link';
import { useSearchParams } from 'next/navigation';
import { Suspense, useEffect, useState } from 'react';
import { callApi, problemText } from '@/client/api';

function Confirm() {
  const params = useSearchParams();
  const [state, setState] = useState<{ kind: 'working' } | { kind: 'ok' } | { kind: 'error'; text: string }>({ kind: 'working' });

  useEffect(() => {
    let cancelled = false;
    callApi('POST', '/api/v1/auth/confirm-email', { userId: params.get('userId'), token: params.get('token') }).then((r) => {
      if (!cancelled) setState(r.ok ? { kind: 'ok' } : { kind: 'error', text: problemText(r) });
    });
    return () => {
      cancelled = true;
    };
  }, [params]);

  return (
    <main className="mx-auto flex min-h-screen max-w-md flex-col justify-center gap-4 p-8">
      <h1 className="text-3xl font-semibold tracking-tight">Confirm your e-mail</h1>
      {state.kind === 'working' && <p>Checking your link…</p>}
      {state.kind === 'ok' && (
        <p role="status">
          Your address is confirmed. <Link href="/login" className="underline">Sign in</Link>
        </p>
      )}
      {state.kind === 'error' && <p role="alert">{state.text}</p>}
    </main>
  );
}

export default function ConfirmEmailPage() {
  return (
    <Suspense>
      <Confirm />
    </Suspense>
  );
}
