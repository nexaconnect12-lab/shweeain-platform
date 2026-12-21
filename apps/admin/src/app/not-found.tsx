import { AppLink as Link } from '@/components/AppLink';
import { PublicShell } from '@/components/PublicShell';
import { common, nav } from '@/lib/strings';

export default function NotFound() {
  return (
    <PublicShell>
      <h1>{common.notFoundTitle}</h1>
      <p>{common.notFoundBody}</p>
      <p>
        <Link href="/">{nav.dashboard}</Link>
      </p>
    </PublicShell>
  );
}
