'use client';

import Link from 'next/link';
import { useSearchParams } from 'next/navigation';
import { Suspense } from 'react';
import { AuthForm } from '@/components/AuthForm';

function Confirm() {
  const params = useSearchParams();
  return (
    <AuthForm
      title="Confirm your e-mail"
      intro="Choose a password to finish creating your account."
      path="/api/v1/auth/confirm-email"
      submitLabel="Confirm and set password"
      extra={{ userId: params.get('userId'), token: params.get('token') }}
      fields={[{ name: 'password', label: 'Password', type: 'password', autoComplete: 'new-password', hint: 'At least 12 characters. A few random words work well.' }]}
      onSuccess={() => (
        <>
          Your account is ready. <Link href="/login" className="underline">Sign in</Link>
        </>
      )}
    />
  );
}

export default function ConfirmEmailPage() {
  return (
    <Suspense>
      <Confirm />
    </Suspense>
  );
}
