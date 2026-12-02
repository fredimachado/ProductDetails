import { ApolloClient, HttpLink, InMemoryCache } from "@apollo/client";
import { ApolloProvider } from "@apollo/client/react";
import AdminApp from "./admin/AdminApp";
import ProductList from "./components/ProductList";
import { GRAPHQL_URL } from "./config";

const client = new ApolloClient({
  link: new HttpLink({ uri: GRAPHQL_URL }),
  cache: new InMemoryCache()
});

const App = () => {
  return (
    <ApolloProvider client={client}>
      {window.location.pathname.startsWith("/admin") ? <AdminApp /> : <ProductList />}
    </ApolloProvider>
  )
}

export default App
