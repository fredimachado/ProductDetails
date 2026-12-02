import { useCallback, useEffect, useState } from "react";
import LoginForm from "./LoginForm";
import ProductsAdmin from "./ProductsAdmin";
import { clearSession, loadSession } from "./session";

const tabs = ["Products", "Promotions"];
const expiryMessage = "Your session expired, log in again";

export default function AdminApp() {
  const [session, setSession] = useState(loadSession);
  const [activeTab, setActiveTab] = useState(tabs[0]);
  const [message, setMessage] = useState("");

  const endSession = useCallback((message = "") => {
    clearSession();
    setSession(null);
    setActiveTab(tabs[0]);
    setMessage(message);
  }, []);

  useEffect(() => {
    if (!session) return;

    function checkSession() {
      if (!loadSession()) endSession(expiryMessage);
    }

    function onUnauthorized(event) {
      endSession(event.detail.expired ? expiryMessage : "");
    }

    window.addEventListener("focus", checkSession);
    window.addEventListener("productdetails-admin-unauthorized", onUnauthorized);
    return () => {
      window.removeEventListener("focus", checkSession);
      window.removeEventListener("productdetails-admin-unauthorized", onUnauthorized);
    };
  }, [session, endSession]);

  if (!session) return <LoginForm onLogin={setSession} message={message} />;

  return (
    <main className="mx-auto max-w-[1440px] px-6 py-8">
      <header className="flex flex-wrap items-center justify-between gap-4 border-b border-border pb-4">
        <h1 className="text-lg font-extrabold">Admin</h1>
        <div className="flex items-center gap-4">
          <a href="/" className="text-text-muted underline">View store</a>
          <button type="button" onClick={() => endSession()} className="rounded-md border border-border bg-surface px-3 py-2">
            Logout
          </button>
        </div>
      </header>
      <nav aria-label="Admin sections" className="my-4 flex gap-2">
        {tabs.map((tab) => (
          <button
            key={tab}
            type="button"
            aria-pressed={tab === activeTab}
            onClick={() => setActiveTab(tab)}
            className="rounded-md border border-border bg-surface px-4 py-2 aria-pressed:bg-primary aria-pressed:text-on-primary"
          >
            {tab}
          </button>
        ))}
      </nav>
      <section aria-label={activeTab}>
        {activeTab === "Products" ? (
          <ProductsAdmin token={session.token} />
        ) : (
          <p className="rounded-md bg-surface p-4 text-text-muted">Promotions will be available here.</p>
        )}
      </section>
    </main>
  );
}
