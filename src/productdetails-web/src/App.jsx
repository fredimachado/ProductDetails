import { ApolloClient, HttpLink, InMemoryCache } from "@apollo/client";
import { ApolloProvider } from "@apollo/client/react";
import ProductList from "./components/ProductList"

const client = new ApolloClient({
  // The AppHost injects VITE_GRAPHQL_URL; the fallback keeps `npm run dev` working standalone.
  link: new HttpLink({ uri: import.meta.env.VITE_GRAPHQL_URL ?? "http://localhost:5076/graphql/" }),
  cache: new InMemoryCache()
});

const App = () => {
  return (
    <ApolloProvider client={client}>
      <ProductList />
    </ApolloProvider>
  )
}

export default App