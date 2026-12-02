import { createContext, useContext, useState } from "react";
import { login as apiLogin, logout as apiLogout, isLoggedIn } from "./api";

const AuthContext = createContext(null);

export function AuthProvider({ children }) {
  const [loggedIn, setLoggedIn] = useState(isLoggedIn());

  async function login(username, password) {
    await apiLogin(username, password);
    setLoggedIn(true);
  }

  function logout() {
    apiLogout();
    setLoggedIn(false);
  }

  return (
    <AuthContext.Provider value={{ loggedIn, login, logout }}>
      {children}
    </AuthContext.Provider>
  );
}

// eslint-disable-next-line react-refresh/only-export-components
export function useAuth() {
  return useContext(AuthContext);
}