import { BrowserRouter, Routes, Route } from "react-router-dom";
import { AuthProvider } from "./AuthContext";
import { AppStateProvider } from "./AppStateContext";
import ProtectedRoute from "./ProtectedRoute";
import Login from "./pages/Login";
import LandingMenu from "./pages/LandingMenu";
import SensorIngestion from "./pages/SensorIngestion";
import CommandStream from "./pages/CommandStream";
import NetworkTopology from "./pages/NetworkTopology";
import "./App.css";
import "./Part2.css";
import "./Part3.css";

export default function App() {
  return (
    <AuthProvider>
      <AppStateProvider>
        <BrowserRouter>
          <Routes>
            <Route path="/login" element={<Login />} />
            <Route path="/" element={<ProtectedRoute><LandingMenu /></ProtectedRoute>} />
            <Route path="/ingestion" element={<ProtectedRoute><SensorIngestion /></ProtectedRoute>} />
            <Route path="/stream" element={<ProtectedRoute><CommandStream /></ProtectedRoute>} />
            <Route path="/topology" element={<ProtectedRoute><NetworkTopology /></ProtectedRoute>} />
          </Routes>
        </BrowserRouter>
      </AppStateProvider>
    </AuthProvider>
  );
}
