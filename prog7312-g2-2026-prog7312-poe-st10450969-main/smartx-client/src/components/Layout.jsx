import Header from "./Header";

export default function Layout({ children }) {
  return (
    <div className="app-shell">
      <Header />
      <main className="app-content">{children}</main>
    </div>
  );
}