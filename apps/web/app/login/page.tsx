'use client';

import Link from 'next/link';
import { useRouter } from 'next/navigation';
import { AuthForm } from '@/components/AuthForm';

export default function LoginPage() {
  const router = useRouter();
  return (
    <AuthForm
      title="Sign in"
      path="/api/v1/auth/login"
      submitLabel="Sign in"
      fields={[
        { name: 'email', label: 'E-mail', type: 'email', autoComplete: 'email' },
        { name: 'password', label: 'Password', type: 'password', autoComplete: 'current-password' },
      ]}
      onSuccess={() => {
        router.push('/account');
        return 'Signed in. Taking you to your account…';
      }}
      footer={
        <>
          <Link href="/forgot-password" className="underline">Forgot your password?</Link> · <Link href="/register" className="underline">Create an account</Link>
        </>
      }
    />
  );
}
