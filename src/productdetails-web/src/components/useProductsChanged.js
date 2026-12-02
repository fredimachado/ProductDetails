import { useEffect, useRef } from "react";
import { HubConnectionBuilder } from "@microsoft/signalr";
import { API_URL } from "../config";

// Calls onChange (debounced 300 ms) whenever the API reports a product change, and once after a reconnect,
// because events sent while disconnected are lost.
export function useProductsChanged(onChange) {
  const latest = useRef(onChange);
  useEffect(() => {
    latest.current = onChange;
  });

  useEffect(() => {
    let timer;
    const notify = () => {
      clearTimeout(timer);
      timer = setTimeout(() => latest.current(), 300);
    };
    const connection = new HubConnectionBuilder()
      .withUrl(`${API_URL}/hubs/products`, { withCredentials: false })
      .withAutomaticReconnect()
      .build();
    connection.on("ProductsChanged", notify);
    connection.onreconnected(notify);
    connection.start().catch((err) => console.warn("Product updates unavailable:", err));
    return () => {
      clearTimeout(timer);
      connection.stop();
    };
  }, []);
}
