import { ApolloClient, HttpLink, InMemoryCache } from "@apollo/client";
import { ApolloProvider } from "@apollo/client/react";
import ProductList from "./components/ProductList"

const client = new ApolloClient({
  link: new HttpLink({ uri: "http://localhost:5076/graphql/" }),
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