import React from 'react'
import { createRoot } from 'react-dom/client'
import { HashRouter } from 'react-router-dom'
import './vinacore-ui/styles/vinacore-responsive.css'
import App from './App.jsx'
import { VinaI18nProvider } from './vinacore-ui/index.js'
import './styles.css'
import './dashboard.css'

createRoot(document.getElementById('root')).render(
  <VinaI18nProvider>
    <HashRouter>
      <App />
    </HashRouter>
  </VinaI18nProvider>
)
