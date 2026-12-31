import { useCallback, useEffect, useMemo, useState } from 'react'
import {
  ArrowLeft, ArrowRight, Check, ChevronRight, CircleHelp, Crown, Eye,
  EyeOff, Flame, KeyRound, LockKeyhole, PartyPopper, RotateCcw, Shield,
  Skull, Sparkles, Sun, Swords, Users, X,
} from 'lucide-react'

type Player = { id: number; name: string; active: boolean }
type GameStatus = { started: boolean; finished: boolean; activeCount: number; eliminatedCount: number; players: Player[] }
type Mission = { playerId: number; playerName: string; targetName: string; challenge: string }
type Page = 'home' | 'dashboard' | 'mission-select' | 'mission' | 'elimination' | 'admin' | 'victory'
type ConfirmAction = 'reset' | 'restart' | null

async function api<T>(path: string, init?: RequestInit): Promise<T> {
  let response: Response
  try {
    response = await fetch(path, { ...init, headers: { 'Content-Type': 'application/json', ...init?.headers } })
  } catch {
    throw new Error('Connexion impossible. Vérifie le réseau puis réessaie.')
  }
  if (!response.ok) {
    const body = await response.json().catch(() => null) as { message?: string } | null
    throw new Error(body?.message ?? `Une erreur est survenue (${response.status}).`)
  }
  return response.json() as Promise<T>
}

const activeTone = 'text-emerald-300'

export default function App() {
  const [page, setPage] = useState<Page>('home')
  const [game, setGame] = useState<GameStatus | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [selectedPlayer, setSelectedPlayer] = useState<number | null>(null)
  const [aloneConfirmed, setAloneConfirmed] = useState(false)
  const [mission, setMission] = useState<Mission | null>(null)
  const [killerId, setKillerId] = useState<number | null>(null)
  const [victimId, setVictimId] = useState<number | null>(null)
  const [confirmElimination, setConfirmElimination] = useState(false)
  const [pin, setPin] = useState('')
  const [adminToken, setAdminToken] = useState<string | null>(null)
  const [adminConfirm, setAdminConfirm] = useState<ConfirmAction>(null)
  const [adminMessage, setAdminMessage] = useState('')

  const refresh = useCallback(async () => {
    const latest = await api<GameStatus>('/api/game/status', { cache: 'no-store' })
    setGame(latest)
    return latest
  }, [])

  useEffect(() => {
    let mounted = true
    api<GameStatus>('/api/game/status', { cache: 'no-store' })
      .then((latest) => {
        if (!mounted) return
        setGame(latest)
        setPage(latest.finished ? 'victory' : latest.started ? 'dashboard' : 'home')
      })
      .catch((cause: unknown) => { if (mounted) setError(cause instanceof Error ? cause.message : 'La partie est momentanément inaccessible.') })
    return () => { mounted = false }
  }, [])

  const maskMission = useCallback(() => {
    setMission(null)
    setSelectedPlayer(null)
    setAloneConfirmed(false)
    setPage('mission-select')
  }, [])

  useEffect(() => {
    if (page !== 'mission') return
    let timer = window.setTimeout(maskMission, 35_000)
    const resetTimer = () => {
      window.clearTimeout(timer)
      timer = window.setTimeout(maskMission, 35_000)
    }
    const onVisibility = () => { if (document.visibilityState !== 'visible') maskMission() }
    const onPageShow = () => maskMission()
    window.addEventListener('pointerdown', resetTimer)
    window.addEventListener('keydown', resetTimer)
    window.addEventListener('touchstart', resetTimer)
    window.addEventListener('pagehide', maskMission)
    window.addEventListener('pageshow', onPageShow)
    window.addEventListener('popstate', maskMission)
    document.addEventListener('visibilitychange', onVisibility)
    return () => {
      window.clearTimeout(timer)
      window.removeEventListener('pointerdown', resetTimer)
      window.removeEventListener('keydown', resetTimer)
      window.removeEventListener('touchstart', resetTimer)
      window.removeEventListener('pagehide', maskMission)
      window.removeEventListener('pageshow', onPageShow)
      window.removeEventListener('popstate', maskMission)
      document.removeEventListener('visibilitychange', onVisibility)
    }
  }, [page, maskMission])

  const winner = useMemo(() => game?.players.find((player) => player.active), [game])
  const activePlayers = game?.players.filter((player) => player.active) ?? []
  const eliminatedPlayers = game?.players.filter((player) => !player.active) ?? []
  const progress = game ? (game.eliminatedCount / game.players.length) * 100 : 0

  const startGame = async () => {
    setError('')
    setBusy(true)
    try {
      const latest = await api<GameStatus>('/api/game/start', { method: 'POST' })
      setGame(latest)
      setPage('dashboard')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Impossible de lancer la partie.') }
    finally { setBusy(false) }
  }

  const revealMission = async () => {
    if (selectedPlayer === null || !aloneConfirmed) return
    setError('')
    setBusy(true)
    try {
      const secret = await api<Mission>(`/api/game/mission/${selectedPlayer}`, { cache: 'no-store' })
      setMission(secret)
      setPage('mission')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Mission indisponible.') }
    finally { setBusy(false) }
  }

  const submitElimination = async () => {
    if (killerId === null || victimId === null) return
    setError('')
    setBusy(true)
    try {
      const latest = await api<GameStatus>('/api/game/eliminations', {
        method: 'POST', body: JSON.stringify({ killerPlayerId: killerId, eliminatedPlayerId: victimId }),
      })
      setGame(latest)
      setConfirmElimination(false)
      setKillerId(null)
      setVictimId(null)
      setPage(latest.finished ? 'victory' : 'dashboard')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Élimination non enregistrée.') }
    finally { setBusy(false) }
  }

  const unlockAdmin = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setError('')
    setBusy(true)
    try {
      const result = await api<{ token: string }>('/api/admin/unlock', { method: 'POST', body: JSON.stringify({ pin }) })
      setAdminToken(result.token)
      setPin('')
      await refresh()
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Code PIN incorrect.') }
    finally { setBusy(false) }
  }

  const runAdminAction = async (action: 'undo' | 'reset' | 'start') => {
    if (!adminToken) return
    setError('')
    setBusy(true)
    try {
      const latest = await api<GameStatus>(`/api/admin/${action}`, {
        method: 'POST', headers: { Authorization: `Bearer ${adminToken}` },
      })
      setGame(latest)
      setAdminConfirm(null)
      setAdminMessage(action === 'undo' ? 'La dernière élimination a été annulée.' : action === 'reset' ? 'La partie a été réinitialisée.' : 'Une nouvelle partie est lancée.')
      if (action === 'reset') setPage('home')
      else if (action === 'start') setPage('dashboard')
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Action administrateur impossible.') }
    finally { setBusy(false) }
  }

  const navigate = (next: Page) => {
    setError('')
    setAdminMessage('')
    if (page === 'mission') maskMission()
    setPage(next)
  }

  return (
    <main className="app-shell min-h-screen text-white">
      <div className="ambient ambient-one" /><div className="ambient ambient-two" />
      <header className="topbar">
        <button className="brand-mark" onClick={() => navigate(game?.started ? (game.finished ? 'victory' : 'dashboard') : 'home')} aria-label="Accueil">
          <span className="brand-icon"><Swords size={17} /></span><span>KILLER<span className="brand-dot">.</span></span>
        </button>
        <div className="topbar-right">
          {game?.started && <span className="live-pill"><i /> EN COURS</span>}
          <button className="icon-button" aria-label="Administration" onClick={() => navigate('admin')}><LockKeyhole size={17} /></button>
        </div>
      </header>

      <div className="page-wrap">
        {error && <div className="alert" role="alert"><CircleHelp size={17} /><span>{error}</span><button onClick={() => setError('')} aria-label="Fermer"><X size={16} /></button></div>}
        {adminMessage && <div className="success-note"><Check size={16} />{adminMessage}</div>}

        {page === 'home' && <section className="hero page-enter">
          <div className="hero-stars"><Sparkles size={15} /><span>LE JEU DU RÉVEILLON</span><Sparkles size={15} /></div>
          <div className="hero-emblem"><div className="emblem-ring"><Swords size={45} strokeWidth={1.4} /></div><span className="emblem-star star-a">✦</span><span className="emblem-star star-b">✧</span></div>
          <p className="eyebrow">UNE SOIRÉE · HUIT JOUEURS · UNE CIBLE</p>
          <h1>KILLER <span>–</span><br /><em>Réveillon 2027</em></h1>
          <p className="hero-copy">La nuit est jeune. Les alliances sont fragiles.<br />Et quelqu’un vous attend au tournant.</p>
          <button className="button button-primary button-large" onClick={startGame} disabled={busy}>
            {busy ? <span className="spinner" /> : <><span>Lancer une nouvelle partie</span><ArrowRight size={18} /></>}
          </button>
          <div className="hero-foot"><span><Users size={15} /> 8 joueurs</span><i /><span><Shield size={15} /> Missions secrètes</span></div>
          <div className="home-shortcuts">
            <button className="text-button" disabled={!game?.started} title={!game?.started ? 'Lancez la partie pour découvrir les missions.' : undefined} onClick={() => navigate('mission-select')}><Eye size={15} /> Découvrir ma mission</button>
            <button className="text-button" onClick={() => navigate('dashboard')}><Users size={15} /> Tableau de la partie</button>
          </div>
        </section>}

        {page === 'dashboard' && <section className="content-page page-enter">
          <div className="section-heading"><div><p className="eyebrow">LE GRAND COMPTE À REBOURS</p><h1>La partie</h1></div><span className="round-icon"><Swords size={20} /></span></div>
          {!game?.started ? <div className="empty-card"><Sparkles size={26} /><h2>La partie n'a pas encore commencé</h2><p>Les huit joueurs attendent le premier signal.</p><button className="button button-primary" onClick={startGame} disabled={busy}>Lancer la partie <ArrowRight size={17} /></button></div> : <>
            <div className="stat-card"><div className="stat-top"><div><span className="stat-label">JOUEURS ENCORE EN JEU</span><div className="stat-number">{game.activeCount}<small> / {game.players.length}</small></div></div><span className="stat-icon"><Users size={21} /></span></div><div className="progress-track"><i style={{ width: `${progress}%` }} /></div><div className="stat-bottom"><span>{game.eliminatedCount} éliminé{game.eliminatedCount > 1 ? 's' : ''}</span><span>{Math.round(progress)}% de la partie</span></div></div>
            <div className="roster-card"><div className="card-heading"><div><span className="section-kicker">SUR LE TERRAIN</span><h2>Encore dans la course</h2></div><span className="count-badge">{activePlayers.length}</span></div><div className="player-list">{activePlayers.map((player, index) => <div className="player-row" key={player.id}><span className="player-avatar">{player.name.slice(0, 1)}</span><span className="player-name">{player.name}</span><span className={`player-state ${activeTone}`}><i /> En jeu</span><span className="row-number">0{index + 1}</span></div>)}</div></div>
            {eliminatedPlayers.length > 0 && <div className="roster-card eliminated-card"><div className="card-heading"><div><span className="section-kicker">ILS ONT RANGÉ LEURS ARMES</span><h2>Éliminés</h2></div><span className="count-badge muted-badge">{eliminatedPlayers.length}</span></div><div className="player-list">{eliminatedPlayers.map((player) => <div className="player-row dimmed" key={player.id}><span className="player-avatar"><Skull size={15} /></span><span className="player-name">{player.name}</span><span className="player-state">Éliminé</span></div>)}</div></div>}
            <div className="dashboard-actions"><button className="button button-primary" onClick={() => navigate('mission-select')}><Eye size={17} /> Découvrir ma mission</button><button className="button button-secondary" onClick={() => navigate('elimination')}><Flame size={17} /> Élimination</button></div>
          </>}
          <p className="privacy-caption"><LockKeyhole size={13} /> Les cibles et les défis restent secrets.</p>
        </section>}

        {page === 'mission-select' && <section className="content-page narrow-page page-enter">
          <button className="back-link" onClick={() => navigate(game?.started ? 'dashboard' : 'home')}><ArrowLeft size={16} /> Retour</button>
          <div className="section-heading"><div><p className="eyebrow">CHUT… C'EST ENTRE NOUS</p><h1>Ta mission</h1></div><span className="round-icon"><Eye size={20} /></span></div>
          <div className="instruction-card"><span className="instruction-number">01</span><div><h2>Qui es-tu ?</h2><p>Choisis ton prénom pour découvrir ta cible.</p></div></div>
          <label className="field-label" htmlFor="player-select">TON PRÉNOM</label>
          <select id="player-select" className="select-field" value={selectedPlayer ?? ''} onChange={(event) => setSelectedPlayer(event.target.value ? Number(event.target.value) : null)}>
            <option value="">Choisir un joueur…</option>{(game?.players ?? []).filter((player) => player.active).map((player) => <option key={player.id} value={player.id}>{player.name}</option>)}
          </select>
          <label className="privacy-check"><input type="checkbox" checked={aloneConfirmed} onChange={(event) => setAloneConfirmed(event.target.checked)} /><span className="custom-check"><Check size={13} /></span><span><strong>Je suis seul·e à regarder l'écran.</strong><small>Promis, personne ne regarde par-dessus ton épaule ?</small></span></label>
          <button className="button button-primary button-large full-width" disabled={busy || selectedPlayer === null || !aloneConfirmed} onClick={revealMission}>{busy ? <span className="spinner" /> : <><Eye size={18} /> Afficher ma mission</>}</button>
          <div className="privacy-warning"><Shield size={16} /><p>Les missions sont confidentielles, mais le téléphone est partagé : chacun peut choisir le prénom d'un autre joueur. Jouez fair-play !</p></div>
        </section>}

        {page === 'mission' && mission && <section className="content-page narrow-page mission-page page-enter">
          <div className="secret-banner"><span className="secret-pulse" /> SECRET — POUR TES YEUX SEULEMENT <span className="secret-pulse" /></div>
          <div className="mission-card"><div className="mission-top"><span className="mission-crest"><Swords size={24} /></span><span className="mission-label">TA MISSION, {mission.playerName.toLocaleUpperCase('fr-FR')}</span></div><p className="target-caption">TA CIBLE</p><h1 className="target-name">{mission.targetName}<span>.</span></h1><div className="mission-divider"><i /><Sparkles size={15} /><i /></div><p className="challenge-label">TON DÉFI</p><p className="challenge-text">{mission.challenge}</p><div className="mission-stamp"><span>À TOI DE JOUER</span><Swords size={15} /></div></div>
          <div className="auto-hide-note"><Sun size={15} /> Cette mission se masquera automatiquement après 35 secondes d'inactivité.</div>
          <button className="button button-secondary full-width" onClick={maskMission}><EyeOff size={17} /> Masquer ma mission</button>
        </section>}

        {page === 'elimination' && <section className="content-page narrow-page page-enter">
          <button className="back-link" onClick={() => navigate('dashboard')}><ArrowLeft size={16} /> Retour à la partie</button>
          <div className="section-heading"><div><p className="eyebrow">UNE CIBLE EN MOINS</p><h1>Élimination</h1></div><span className="round-icon danger-icon"><Flame size={20} /></span></div>
          <div className="instruction-card"><span className="instruction-number danger-number">!</span><div><h2>Confirme ton coup</h2><p>Seule ta cible actuelle peut être éliminée.</p></div></div>
          <label className="field-label" htmlFor="killer-select">QUI A RÉUSSI SON DÉFI ?</label>
          <select id="killer-select" className="select-field" value={killerId ?? ''} onChange={(event) => { setKillerId(event.target.value ? Number(event.target.value) : null); setVictimId(null) }}><option value="">Choisir le joueur…</option>{activePlayers.map((player) => <option key={player.id} value={player.id}>{player.name}</option>)}</select>
          <label className="field-label" htmlFor="victim-select">QUI A ÉTÉ ÉLIMINÉ·E ?</label>
          <select id="victim-select" className="select-field" value={victimId ?? ''} disabled={killerId === null} onChange={(event) => setVictimId(event.target.value ? Number(event.target.value) : null)}><option value="">Choisir la personne…</option>{activePlayers.filter((player) => player.id !== killerId).map((player) => <option key={player.id} value={player.id}>{player.name}</option>)}</select>
          <button className="button button-danger button-large full-width" disabled={killerId === null || victimId === null || busy} onClick={() => setConfirmElimination(true)}><Flame size={18} /> Confirmer l'élimination</button>
          <p className="form-footnote"><Shield size={13} /> Le serveur vérifie que la cible est bien la bonne. Une élimination ne peut être enregistrée qu'une fois.</p>
        </section>}

        {page === 'admin' && <section className="content-page narrow-page page-enter">
          <button className="back-link" onClick={() => navigate(game?.started ? (game.finished ? 'victory' : 'dashboard') : 'home')}><ArrowLeft size={16} /> Retour</button>
          <div className="section-heading"><div><p className="eyebrow">ACCÈS RESTREINT</p><h1>Administration</h1></div><span className="round-icon"><KeyRound size={20} /></span></div>
          {!adminToken ? <form className="admin-login" onSubmit={unlockAdmin}><div className="admin-lock"><LockKeyhole size={25} /></div><h2>Zone réservée</h2><p>Entre le code PIN de l'organisateur pour continuer.</p><label className="field-label" htmlFor="admin-pin">CODE PIN</label><input id="admin-pin" className="select-field" type="password" inputMode="numeric" autoComplete="off" value={pin} onChange={(event) => setPin(event.target.value)} placeholder="••••••" required /><button className="button button-primary full-width" type="submit" disabled={busy}>{busy ? <span className="spinner" /> : <>Déverrouiller <ArrowRight size={17} /></>}</button></form> : <>
            <div className="admin-state"><span className="section-kicker">ÉTAT DE LA PARTIE</span><div className="admin-totals"><span><b>{game?.activeCount ?? 8}</b> en jeu</span><span><b>{game?.eliminatedCount ?? 0}</b> éliminé·es</span></div><div className="player-list admin-roster">{game?.players.map((player) => <div className="player-row" key={player.id}><span className={`state-dot ${player.active ? 'is-active' : ''}`} /><span className={`player-name ${player.active ? '' : 'muted-name'}`}>{player.name}</span><span className="player-state">{player.active ? 'En jeu' : 'Éliminé'}</span></div>)}</div><p className="admin-secret-note"><Shield size={14} /> Aucune mission secrète n'est affichée ici.</p></div>
            <div className="admin-actions"><button className="button button-secondary full-width" disabled={busy || !game?.eliminatedCount} onClick={() => runAdminAction('undo')}><RotateCcw size={16} /> Annuler la dernière élimination</button><button className="button button-danger-outline full-width" disabled={busy} onClick={() => setAdminConfirm('reset')}><X size={16} /> Réinitialiser la partie</button>{game?.finished && <button className="button button-primary full-width" disabled={busy} onClick={() => setAdminConfirm('restart')}><PartyPopper size={17} /> Lancer une nouvelle partie</button>}</div>
            <button className="text-button logout-button" onClick={() => { setAdminToken(null); setPage(game?.started ? (game.finished ? 'victory' : 'dashboard') : 'home') }}>Verrouiller l'administration</button>
          </>}
        </section>}

        {page === 'victory' && <section className="hero victory-hero page-enter"><div className="confetti confetti-one">✦</div><div className="confetti confetti-two">✧</div><div className="victory-crown"><Crown size={35} /></div><p className="eyebrow">LA NUIT A SON ROI / SA REINE</p><h1>BRAVO<span> !</span></h1><p className="victory-caption">La dernière personne encore en jeu…</p><div className="winner-card"><span className="winner-sparkle"><Sparkles size={17} /></span><span className="winner-name">{winner?.name ?? '…'}</span><Crown size={20} className="winner-crown" /></div><p className="victory-copy">Le réveillon lui appartient.<br />Au moins jusqu'à l'année prochaine.</p><button className="button button-primary button-large" disabled={busy} onClick={startGame}>{busy ? <span className="spinner" /> : <><PartyPopper size={18} /> Recommencer une partie</>}</button><button className="text-button victory-admin" onClick={() => navigate('admin')}><KeyRound size={15} /> Options organisateur</button></section>}
      </div>

      <footer className="footer"><span>FAIT AVEC UN PEU DE MYSTÈRE</span><span>✦</span><span>RÉVEILLON 2027</span></footer>

      {confirmElimination && <div className="modal-backdrop" role="presentation" onClick={() => setConfirmElimination(false)}><section className="confirm-modal" role="dialog" aria-modal="true" aria-labelledby="confirm-title" onClick={(event) => event.stopPropagation()}><button className="modal-close" onClick={() => setConfirmElimination(false)} aria-label="Fermer"><X size={18} /></button><span className="modal-icon danger-icon"><Flame size={22} /></span><p className="eyebrow">DERNIÈRE VÉRIFICATION</p><h2 id="confirm-title">C'est définitif ?</h2><p className="modal-copy"><strong>{game?.players.find((player) => player.id === killerId)?.name}</strong> élimine <strong>{game?.players.find((player) => player.id === victimId)?.name}</strong>. La mission sera transférée.</p><button className="button button-danger full-width" disabled={busy} onClick={submitElimination}>{busy ? <span className="spinner" /> : <><Check size={17} /> Oui, confirmer</>}</button><button className="text-button modal-cancel" onClick={() => setConfirmElimination(false)}>Non, revenir</button></section></div>}

      {adminConfirm && <div className="modal-backdrop" role="presentation" onClick={() => setAdminConfirm(null)}><section className="confirm-modal" role="dialog" aria-modal="true" aria-labelledby="admin-confirm-title" onClick={(event) => event.stopPropagation()}><button className="modal-close" onClick={() => setAdminConfirm(null)} aria-label="Fermer"><X size={18} /></button><span className="modal-icon"><RotateCcw size={21} /></span><p className="eyebrow">ACTION ORGANISATEUR</p><h2 id="admin-confirm-title">{adminConfirm === 'reset' ? 'Tout remettre à zéro ?' : 'Nouvelle partie ?'}</h2><p className="modal-copy">{adminConfirm === 'reset' ? 'Toutes les éliminations seront effacées. Aucun joueur ne gardera sa mission.' : 'Les missions vont être redistribuées à tout le monde.'}</p><button className={adminConfirm === 'reset' ? 'button button-danger full-width' : 'button button-primary full-width'} disabled={busy} onClick={() => runAdminAction(adminConfirm === 'reset' ? 'reset' : 'start')}>{busy ? <span className="spinner" /> : <>{adminConfirm === 'reset' ? 'Oui, réinitialiser' : 'Lancer la partie'} <ChevronRight size={17} /></>}</button><button className="text-button modal-cancel" onClick={() => setAdminConfirm(null)}>Annuler</button></section></div>}
    </main>
  )
}
