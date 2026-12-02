import { useState } from "react";
import { login } from "./adminApi";
import { saveSession } from "./session";

export default function LoginForm({ onLogin, message }) {
  const [password, setPassword] = useState("");
  const [error, setError] = useState("");
  const [pending, setPending] = useState(false);

  async function handleSubmit(event) {
    event.preventDefault();
    setError("");
    setPending(true);
    try {
      const session = await login(password);
      saveSession(session);
      onLogin(session);
    } catch (error) {
      setError(error.message);
    } finally {
      setPending(false);
    }
  }

  return (
    <main className="mx-auto max-w-md px-6 py-12">
      <form onSubmit={handleSubmit} className="flex flex-col gap-4 rounded-md border border-border bg-surface p-6">
        <h1 className="text-lg font-extrabold">Admin login</h1>
        <div className="flex flex-col gap-2">
          <label htmlFor="admin-password" className="font-semibold">Password</label>
          <input
            id="admin-password"
            type="password"
            autoComplete="current-password"
            autoFocus
            required
            maxLength={200}
            value={password}
            onChange={(event) => setPassword(event.target.value)}
            className="rounded-md border border-border bg-bg px-3 py-2"
          />
        </div>
        {(error || message) && <p role="alert" className="text-text-muted">{error || message}</p>}
        <button type="submit" disabled={pending} className="rounded-md bg-primary px-4 py-2 font-semibold text-on-primary hover:bg-primary-hover disabled:opacity-60">
          Log in
        </button>
      </form>
    </main>
  );
}
