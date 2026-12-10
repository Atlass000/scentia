'use client';

import Link from 'next/link';
import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { AuthForm } from '@/components/AuthForm';
import { callApi } from '@/client/api';

type Me = { id: string; email: string; displayName: string };

export default function AccountPage() {
  const router = useRouter();
  const [me, setMe] = useState<Me | null>(null);

  useEffect(() => {
    callApi('GET', '/api/v1/me').then((r) => {
      if (r.ok) setMe(r.data as Me);
      else router.replace('/login');
    });
  }, [router]);

  async function logout() {
    await callApi('POST', '/api/v1/auth/logout');
    router.replace('/login');
  }

  if (!me) return <main className="p-8">Loading…</main>;

  return (
    <div className="mx-auto flex max-w-md flex-col gap-2 p-8">
      <h1 className="text-3xl font-semibold tracking-tight">Hello, {me.displayName}</h1>
      <p className="text-stone-600">{me.email}</p>
      <button onClick={logout} className="mt-2 w-fit rounded-md border border-stone-300 px-4 py-2">
        Sign out
      </button>
      <section className="mt-6">
        <AuthForm
          title="Change password"
          path="/api/v1/auth/change-password"
          submitLabel="Change password"
          fields={[
            { name: 'currentPassword', label: 'Current password', type: 'password', autoComplete: 'current-password' },
            { name: 'newPassword', label: 'New password', type: 'password', autoComplete: 'new-password' },
          ]}
          onSuccess={() => 'Password changed. Your other sessions were signed out.'}
        />
      </section>
      <section>
        <AuthForm
          title="Delete account"
          intro="This permanently deletes your account. Confirm with your password."
          path="/api/v1/me"
          method="DELETE"
          submitLabel="Delete my account"
          fields={[{ name: 'password', label: 'Password', type: 'password', autoComplete: 'current-password' }]}
          onSuccess={() => (
            <>
              Your account was deleted. <Link href="/" className="underline">Back to start</Link>
            </>
          )}
        />
      </section>
    </div>
  );
}
