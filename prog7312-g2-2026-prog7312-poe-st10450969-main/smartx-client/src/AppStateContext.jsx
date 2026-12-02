import { createContext, useContext, useState } from "react";

const AppStateContext = createContext(null);

// Page state lives here, above the router, so it survives moving between the three modules.
export function AppStateProvider({ children }) {
  const [stream, setStream] = useState({ q: "", category: "", state: "", selectedMac: "" });
  const [topology, setTopology] = useState({ selected: "", algorithm: "prim", from: "", to: "" });

  return (
    <AppStateContext.Provider value={{ stream, setStream, topology, setTopology }}>
      {children}
    </AppStateContext.Provider>
  );
}

// eslint-disable-next-line react-refresh/only-export-components
export function useAppState() {
  return useContext(AppStateContext);
}
