import {
  useEffect,
  useRef,
  useState,
  type FormEvent,
  type ReactNode,
} from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { apiRequest, ApiError } from '@/lib/apiClient';

const API = '/api/auth';

interface UserDto {
  id: string;
  email: string;
  displayName: string;
  avatarUrl: string | null;
}

function getError(error: unknown): string {
  if (error instanceof ApiError) {
    return error.message;
  }
  return 'Something went wrong. Please try again.';
}

function AuthLayout({
  title,
  children,
}: {
  title: string;
  children: ReactNode;
}) {
  return (
    <main className="flex min-h-screen items-center justify-center bg-canvas p-6">
      <div className="w-full max-w-md rounded-lg border border-border bg-surface p-6 shadow-sm">
        <h1 className="mb-6 text-2xl font-semibold text-ink">{title}</h1>
        {children}
      </div>
    </main>
  );
}

function PasswordField({
  value,
  onChange,
  placeholder,
  autoComplete,
  required = true,
  minLength,
}: {
  value: string;
  onChange: (value: string) => void;
  placeholder: string;
  autoComplete: string;
  required?: boolean;
  minLength?: number;
}) {
  const [visible, setVisible] = useState(false);

  return (
    <div className="relative">
      <Input
        type={visible ? 'text' : 'password'}
        placeholder={placeholder}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        autoComplete={autoComplete}
        required={required}
        minLength={minLength}
        className="pr-12"
      />

      <button
        type="button"
        onClick={() => setVisible((current) => !current)}
        aria-label={visible ? 'Hide password' : 'Show password'}
        aria-pressed={visible}
        className="absolute right-3 top-1/2 -translate-y-1/2 text-muted hover:text-ink"
      >
        {visible ? (
          <svg
            xmlns="http://www.w3.org/2000/svg"
            width="20"
            height="20"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth="2"
            strokeLinecap="round"
            strokeLinejoin="round"
            aria-hidden="true"
          >
            <path d="M3 3l18 18" />
            <path d="M10.6 10.6a2 2 0 0 0 2.8 2.8" />
            <path d="M9.9 5.2A10.8 10.8 0 0 1 12 5c5 0 9 7 9 7a15.7 15.7 0 0 1-3 3.8" />
            <path d="M6.2 6.2C3.8 7.8 3 12 3 12s4 7 9 7a9.8 9.8 0 0 0 4-.8" />
          </svg>
        ) : (
          <svg
            xmlns="http://www.w3.org/2000/svg"
            width="20"
            height="20"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth="2"
            strokeLinecap="round"
            strokeLinejoin="round"
            aria-hidden="true"
          >
            <path d="M2 12s3.6-7 10-7 10 7 10 7-3.6 7-10 7S2 12 2 12z" />
            <circle cx="12" cy="12" r="3" />
          </svg>
        )}
      </button>
    </div>
  );
}

export function RegisterPage() {
  const navigate = useNavigate();
  const [displayName, setDisplayName] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(false);

  async function handleSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    setError('');
    setLoading(true);

    try {
      await apiRequest(`${API}/register`, {
        method: 'POST',
        body: JSON.stringify({ displayName, email, password }),
      });

      navigate(`/resend-verification?email=${encodeURIComponent(email)}`, {
        state: { message: 'Verification email sent. Please check your inbox.' },
      });
    } catch (err) {
      setError(getError(err));
    } finally {
      setLoading(false);
    }
  }

  return (
    <AuthLayout title="Create Account">
      <form onSubmit={handleSubmit} className="space-y-4">
        <Input
          placeholder="Full name"
          value={displayName}
          onChange={(e) => setDisplayName(e.target.value)}
          autoComplete="name"
          required
          minLength={2}
          maxLength={100}
        />

        <Input
          type="email"
          placeholder="Email address"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          autoComplete="email"
          required
        />

        <PasswordField
          placeholder="Password (8+ characters, uppercase and digit)"
          value={password}
          onChange={setPassword}
          autoComplete="new-password"
          minLength={8}
        />

        {error && <p role="alert" className="text-sm text-danger">{error}</p>}

        <Button type="submit" className="w-full" disabled={loading}>
          {loading ? 'Creating account...' : 'Create Account'}
        </Button>
      </form>

      <p className="mt-4 text-sm text-muted">
        Already have an account?{' '}
        <Link className="text-primary" to="/login">Sign in</Link>
      </p>
    </AuthLayout>
  );
}

export function LoginPage() {
  const navigate = useNavigate();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [rememberMe, setRememberMe] = useState(false);
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(false);

  async function handleSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    setError('');
    setLoading(true);

    try {
      await apiRequest<UserDto>(`${API}/login`, {
        method: 'POST',
        body: JSON.stringify({ email, password, rememberMe }),
      });

      navigate('/auth/session');
    } catch (err) {
      setError(getError(err));
    } finally {
      setLoading(false);
    }
  }

  return (
    <AuthLayout title="Sign In">
      <form onSubmit={handleSubmit} className="space-y-4">
        <Input
          type="email"
          placeholder="Email address"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          autoComplete="email"
          required
        />

        <PasswordField
          placeholder="Password"
          value={password}
          onChange={setPassword}
          autoComplete="current-password"
        />

        <label className="flex items-center gap-2 text-sm text-ink">
          <input
            type="checkbox"
            checked={rememberMe}
            onChange={(e) => setRememberMe(e.target.checked)}
          />
          Remember me
        </label>

        {error && <p role="alert" className="text-sm text-danger">{error}</p>}

        <Button type="submit" className="w-full" disabled={loading}>
          {loading ? 'Signing in...' : 'Sign In'}
        </Button>
      </form>

      {/* Google Sign-in */}
      <div className="my-5 flex items-center gap-3">
        <div className="h-px flex-1 bg-border" />
        <span className="text-xs text-muted">OR CONTINUE WITH</span>
        <div className="h-px flex-1 bg-border" />
      </div>

      <a
        href={`${API}/google/login?returnUrl=${encodeURIComponent('/auth/session')}`}
        className="flex w-full items-center justify-center gap-3 rounded-md border border-border bg-surface px-4 py-2.5 text-sm font-medium text-ink transition-colors hover:bg-canvas focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
      >
        <svg
          xmlns="http://www.w3.org/2000/svg"
          width="20"
          height="20"
          viewBox="0 0 48 48"
          aria-hidden="true"
        >
          <path
            fill="#EA4335"
            d="M24 9.5c3.54 0 6.71 1.22 9.21 3.6l6.85-6.85C35.9 2.38 30.47 0 24 0 14.62 0 6.51 5.38 2.56 13.22l7.98 6.19C12.43 13.72 17.74 9.5 24 9.5z"
            transform="translate(0 4)"
          />
          <path
            fill="#4285F4"
            d="M46.98 24.55c0-1.57-.15-3.09-.38-4.55H24v9.02h12.94c-.58 2.96-2.26 5.48-4.74 7.18l7.65 5.94c4.47-4.13 7.13-10.2 7.13-17.59z"
          />
          <path
            fill="#FBBC05"
            d="M10.53 28.59a14.4 14.4 0 0 1 0-9.18l-7.98-6.19a23.94 23.94 0 0 0 0 21.56l7.98-6.19z"
            transform="translate(0 4)"
          />
          <path
            fill="#34A853"
            d="M24 48c6.47 0 11.93-2.13 15.9-5.86l-7.65-5.94c-2.13 1.45-4.84 2.3-8.25 2.3-6.26 0-11.57-4.22-13.46-9.91l-7.98 6.19C6.51 42.62 14.62 48 24 48z"
            transform="translate(0 -4)"
          />
        </svg>
        Continue with Google
      </a>

      <div className="mt-4 space-y-2 text-sm">
        <p>
          Don't have an account?{' '}
          <Link className="text-primary" to="/register">Register</Link>
        </p>
        <p>
          <Link className="text-primary" to="/resend-verification">
            Resend verification email
          </Link>
        </p>
      </div>
    </AuthLayout>
  );
}

export function VerifyEmailPage() {
  const [params] = useSearchParams();
  const userId = params.get('userId');
  const token = params.get('token');

  const verificationStarted = useRef(false);
  const [message, setMessage] = useState('Verifying your email...');
  const [error, setError] = useState(false);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    if (verificationStarted.current) return;

    verificationStarted.current = true;

    if (!userId || !token) {
      setMessage('Invalid or incomplete verification link.');
      setError(true);
      setLoading(false);
      return;
    }

    apiRequest(`${API}/verify-email`, {
      method: 'POST',
      body: JSON.stringify({ userId, token }),
    })
      .then(() => {
        setMessage('Your email has been verified successfully.');
        setError(false);
      })
      .catch((err) => {
        setMessage(getError(err));
        setError(true);
      })
      .finally(() => setLoading(false));
  }, [userId, token]);

  return (
    <AuthLayout title="Email Verification">
      <p
        role="status"
        className={error ? 'text-danger' : 'text-ink'}
      >
        {message}
      </p>

      {loading && (
        <p className="mt-2 text-sm text-muted">Please wait...</p>
      )}

      <Link className="mt-4 inline-block text-primary" to="/login">
        Go to Sign In
      </Link>
    </AuthLayout>
  );
}

export function ResendVerificationPage() {
  const [params] = useSearchParams();
  const [email, setEmail] = useState(params.get('email') ?? '');
  const [message, setMessage] = useState('');
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(false);

  async function handleSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    setMessage('');
    setError('');
    setLoading(true);

    try {
      const result = await apiRequest<{ message: string }>(
        `${API}/resend-verification`,
        {
          method: 'POST',
          body: JSON.stringify({ email }),
        },
      );

      setMessage(result.message);
    } catch (err) {
      setError(getError(err));
    } finally {
      setLoading(false);
    }
  }

  return (
    <AuthLayout title="Resend Verification Email">
      <form onSubmit={handleSubmit} className="space-y-4">
        <Input
          type="email"
          placeholder="Email address"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          autoComplete="email"
          required
        />

        {message && (
          <p role="status" className="text-sm text-green-600">{message}</p>
        )}

        {error && (
          <p role="alert" className="text-sm text-danger">{error}</p>
        )}

        <Button type="submit" className="w-full" disabled={loading}>
          {loading ? 'Sending...' : 'Resend Email'}
        </Button>
      </form>

      <Link className="mt-4 inline-block text-primary" to="/login">
        Back to Sign In
      </Link>
    </AuthLayout>
  );
}

export function SessionPage() {
  const navigate = useNavigate();
  const [user, setUser] = useState<UserDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  useEffect(() => {
    let active = true;

    apiRequest<UserDto>(`${API}/me`)
      .then((result) => {
        if (active) setUser(result);
      })
      .catch(() => {
        if (active) navigate('/login', { replace: true });
      })
      .finally(() => {
        if (active) setLoading(false);
      });

    return () => {
      active = false;
    };
  }, [navigate]);

  async function handleLogout() {
    setError('');

    try {
      await apiRequest(`${API}/logout`, { method: 'POST' });
      navigate('/login', { replace: true });
    } catch (err) {
      setError(getError(err));
    }
  }

  if (loading) {
    return <AuthLayout title="Loading Session...">Please wait.</AuthLayout>;
  }

  return (
    <AuthLayout title="Your Account">
      {user && (
        <div className="space-y-3">
          <p><strong>Name:</strong> {user.displayName}</p>
          <p><strong>Email:</strong> {user.email}</p>

          {error && (
            <p role="alert" className="text-sm text-danger">{error}</p>
          )}

          <Button onClick={handleLogout} className="w-full">
            Logout
          </Button>
        </div>
      )}
    </AuthLayout>
  );
}
