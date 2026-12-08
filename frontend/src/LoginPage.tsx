import { useState, type FormEvent } from "react";
import { signIn } from "./auth";

/** TEC-01: sign-in screen for Maintenance agents, managers and technicians. */
function LoginPage() {
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setError("");
    const message = await signIn(username.trim(), password);
    setBusy(false);
    if (message) {
      setError(message);
      setPassword("");
    }
  };

  return (
    <div className="login-wrap">
      <form className="panel login" onSubmit={submit} aria-labelledby="login-title">
        <div className="panel-header">
          <h1 id="login-title">City Management: Maintenance</h1>
          <p>Sign in with your Maintenance account.</p>
        </div>

        {error && <div className="alert alert-error" role="alert">{error}</div>}

        <label className="field">
          Username
          <input autoFocus autoComplete="username" value={username} onChange={(e) => setUsername(e.target.value)} required />
        </label>
        <label className="field">
          Password
          <input type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} required />
        </label>

        <button className="btn-primary" type="submit" disabled={busy || !username || !password}>
          {busy ? "Signing in…" : "Sign in"}
        </button>

        <p className="login-note">Access depends on your role: Agent, Manager or Technician.</p>
      </form>
    </div>
  );
}

export default LoginPage;
