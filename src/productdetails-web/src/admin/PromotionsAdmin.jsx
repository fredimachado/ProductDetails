import { gql } from "@apollo/client";
import { useQuery } from "@apollo/client/react";
import { useState } from "react";
import { createPromotion, stopPromotion } from "./adminApi";

const PRODUCTS_QUERY = gql`
  query PromotionProducts {
    products {
      stockcode
      name
      price
      wasPrice
    }
  }
`;

const fieldClass = "rounded-md border border-border bg-bg px-3 py-2";

function defaultEnd() {
  const end = new Date();
  end.setDate(end.getDate() + 7);
  const localTime = new Date(end.getTime() - end.getTimezoneOffset() * 60_000);
  return localTime.toISOString().slice(0, 16);
}

export default function PromotionsAdmin({ token }) {
  const { data, loading, error, refetch } = useQuery(PRODUCTS_QUERY, { fetchPolicy: "network-only" });
  const [endDefault] = useState(defaultEnd);
  const [pending, setPending] = useState(false);
  const [feedback, setFeedback] = useState(null);
  const [stopping, setStopping] = useState(false);
  const [stopFeedback, setStopFeedback] = useState(null);
  const [refreshError, setRefreshError] = useState("");

  const products = data?.products ?? [];
  const eligibleProducts = products.filter((product) => product.wasPrice == null);
  const onSale = products.filter((product) => product.wasPrice != null);

  async function handleSubmit(event) {
    event.preventDefault();
    const form = event.currentTarget;
    const fields = new FormData(form);
    const product = eligibleProducts.find((item) => item.stockcode === fields.get("stockcode"));
    const price = Number(fields.get("promotionalPrice"));
    const now = new Date();
    const end = new Date(fields.get("end"));

    if (!product) {
      setFeedback({ error: "Choose a product that is available for promotion." });
      return;
    }
    if (!(price < product.price)) {
      setFeedback({ error: `Promotional price must be less than $${product.price.toFixed(2)}.` });
      return;
    }
    if (!(end > now)) {
      setFeedback({ error: "End time must be in the future." });
      return;
    }

    setFeedback(null);
    setPending(true);
    try {
      await createPromotion(token, {
        stockcode: product.stockcode,
        promotionalPrice: price,
        startDateUtc: now.toISOString(),
        endDateUtc: end.toISOString(),
      });
      form.reset();
      setFeedback({ success: "Promotion created. The sale price appears once the promotion worker applies it, usually within about 10 seconds." });
    } catch (error) {
      setFeedback({ error: error.message });
    } finally {
      setPending(false);
    }
  }

  async function handleStop(stockcode) {
    setStopFeedback(null);
    setStopping(true);
    try {
      await stopPromotion(token, stockcode);
      setStopFeedback({
        success:
          "Promotion stopped. The regular price returns once the promotion worker reverts it, usually within about 10 seconds.",
      });
    } catch (error) {
      setStopFeedback({ error: error.message });
    } finally {
      setStopping(false);
    }
  }

  async function refreshSales() {
    setRefreshError("");
    try {
      await refetch();
    } catch (error) {
      setRefreshError(error.message);
    }
  }

  return (
    <div className="grid items-start gap-6 lg:grid-cols-[minmax(18rem,24rem)_1fr]">
      <form
        onSubmit={handleSubmit}
        aria-labelledby="promotion-form-title"
        className="rounded-md border border-border bg-surface p-4"
      >
        <h2 id="promotion-form-title" className="mb-4 text-lg font-bold">Create promotion</h2>
        <fieldset disabled={pending || loading || eligibleProducts.length === 0} className="flex flex-col gap-4">
          <div className="flex flex-col gap-1">
            <label htmlFor="promotion-product">Product</label>
            <select id="promotion-product" name="stockcode" defaultValue="" required className={fieldClass}>
              <option value="" disabled>Choose a product</option>
              {eligibleProducts.map((product) => (
                <option key={product.stockcode} value={product.stockcode}>
                  {product.stockcode} · {product.name} (${product.price.toFixed(2)})
                </option>
              ))}
            </select>
          </div>
          <label className="flex flex-col gap-1">
            Promotional price
            <input name="promotionalPrice" type="number" min="0" step="any" required className={fieldClass} />
          </label>
          <label className="flex flex-col gap-1">
            End (local time)
            <input name="end" type="datetime-local" defaultValue={endDefault} required className={fieldClass} />
          </label>
          <button type="submit" className="rounded-md bg-primary px-4 py-2 font-semibold text-on-primary disabled:opacity-60">
            Create promotion
          </button>
        </fieldset>
        {data && eligibleProducts.length === 0 && <p className="mt-4 text-text-muted">No products are available for promotion.</p>}
        {feedback?.error && <p role="alert" className="mt-4 whitespace-pre-line">{feedback.error}</p>}
        {feedback?.success && <p role="status" className="mt-4">{feedback.success}</p>}
      </form>
      <section aria-labelledby="on-sale-title" className="flex flex-col gap-3">
        <div className="flex items-center justify-between gap-4">
          <h2 id="on-sale-title" className="text-lg font-bold">On sale now</h2>
          <button
            type="button"
            onClick={refreshSales}
            disabled={loading}
            className="rounded-md border border-border bg-surface px-3 py-2 disabled:opacity-60"
          >
            Refresh
          </button>
        </div>
        <p className="text-text-muted">Derived from current product prices.</p>
        {stopFeedback?.error && <p role="alert" className="whitespace-pre-line">{stopFeedback.error}</p>}
        {stopFeedback?.success && <p role="status">{stopFeedback.success}</p>}
        {(refreshError || error) && <p role="alert">{refreshError || error.message}</p>}
        {loading && !data && <p role="status" className="text-text-muted">Loading products…</p>}
        {data && onSale.length === 0 && <p className="text-text-muted">No products are on sale.</p>}
        {onSale.length > 0 && (
          <div className="overflow-x-auto rounded-md border border-border">
            <table aria-labelledby="on-sale-title" className="w-full text-left">
              <thead className="bg-surface">
                <tr>
                  <th scope="col" className="px-3 py-2">Product</th>
                  <th scope="col" className="px-3 py-2 text-right">Sale price</th>
                  <th scope="col" className="px-3 py-2 text-right">Regular price</th>
                  <th scope="col" className="px-3 py-2"><span className="sr-only">Actions</span></th>
                </tr>
              </thead>
              <tbody>
                {onSale.map((product) => (
                  <tr key={product.stockcode} className="border-t border-border">
                    <td className="px-3 py-2">
                      {product.name}
                      <span className="block text-sm text-text-muted">{product.stockcode}</span>
                    </td>
                    <td className="px-3 py-2 text-right tabular-nums">${product.price.toFixed(2)}</td>
                    <td className="px-3 py-2 text-right text-text-muted tabular-nums">${product.wasPrice.toFixed(2)}</td>
                    <td className="px-3 py-2 text-right">
                      <button
                        type="button"
                        onClick={() => handleStop(product.stockcode)}
                        disabled={stopping}
                        aria-label={`Stop promotion for ${product.stockcode}`}
                        className="rounded-md border border-border bg-surface px-3 py-2 disabled:opacity-60"
                      >
                        Stop
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  );
}
