import type { MetadataRoute } from 'next';

export default function robots(): MetadataRoute.Robots {
  const site = process.env.SITE_URL ?? 'http://localhost:3000';
  return {
    rules: { userAgent: '*', allow: '/', disallow: ['/api/', '/account', '/admin', '/confirm-email', '/reset-password', '/for-you', '/two-factor', '/unsubscribe', '/forgot-password'] },
    sitemap: `${site}/sitemap.xml`,
  };
}
