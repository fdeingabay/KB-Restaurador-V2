---
name: conventional-commit
description: Crea un commit con mensaje en formato Conventional Commits a partir de los cambios actuales. Solo hace push si el usuario lo pide explícitamente. Se usa cuando el usuario pide comitear, commitear, crear o hacer un commit.
---

# Conventional Commit

## Procedimiento

1. Revisá qué cambió: `git status`, `git diff` y `git diff --staged`.
2. Agregá solo los archivos del cambio que pidió el usuario, nombrándolos uno por uno.
   No uses `git add -A` ni `git add .`. Si hay archivos sin trackear o cambios sin
   relación con el pedido, no los incluyas: preguntá.
3. Si los cambios son de distinta naturaleza (por ejemplo, un `fix` y un `docs`),
   proponé commits separados.
4. Nunca commitees secretos (`.env`, credenciales, tokens). Si aparecen, frená y avisá.
5. Escribí el mensaje con el formato de abajo y commiteá pasándolo por heredoc
   (`git commit -F - <<'EOF'`).
6. Verificá con `git log -1` y `git status`.
7. **Push solo si el usuario lo pidió explícitamente** ("pusheá", "subilo"). Si no lo
   pidió, terminá diciendo que el commit quedó local.

Si Git no tiene `user.name` o `user.email` configurados, no toques `git config`: usá la
identidad de los commits anteriores solo para ese commit
(`git -c user.name=… -c user.email=… commit …`) y avisale al usuario.

## Formato

```
tipo(scope): descripción

Cuerpo opcional: qué cambió y por qué.

Footer opcional.
```

**Título**: hasta 72 caracteres, en minúscula, sin punto final y con el verbo en
infinitivo (agregar, corregir, aclarar).

**Tipo**:
- **feat**: funcionalidad nueva.
- **fix**: corrección de un error.
- **docs**: documentación (PRD, README, AGENTS.md).
- **refactor**: cambio de código que no cambia el comportamiento.
- **perf**: mejora de rendimiento sin cambiar el comportamiento.
- **test**: agregar o corregir tests, sin cambiar código de producción.
- **build**: compilación y empaquetado (`.csproj`, dependencias NuGet, `dotnet publish`).
- **ci**: configuración de integración continua.
- **chore**: mantenimiento que no cambia código de producción, tests ni build
  (configuración del repo, skills, `.gitignore`).

**Scope**: opcional. Una palabra en minúscula que nombre la parte del proyecto que se
toca (`prd`, `skills`, `ingesta`…). Antes de inventar uno, revisá `git log --oneline` y
reusá el que ya se haya usado para esa parte.

**Cuerpo**: opcional. Explica qué cambió y por qué, no cómo. Líneas de hasta 72
caracteres.

**Cambio incompatible**: `!` después del tipo o del scope (`feat(app)!: …`) y un footer
`BREAKING CHANGE: <qué deja de funcionar>`.

**Atribución**: si las instrucciones del entorno piden una línea de atribución
(`Co-Authored-By`), va como último footer.

## Ejemplos

```
feat(ingesta): reanudar una ingesta interrumpida
fix(parseo): conservar las comas URL-encodeadas dentro de un valor
docs(prd): aclarar el criterio de control de acceso
chore(skills): completar los tipos del skill conventional-commit
```

```
fix(variantes): no fusionar valores sin elección del restaurador

Al aceptar un grupo se marcaban como alias todos los valores, incluso
los que el restaurador no había elegido. RF-10 pide que los no marcados
queden como valores distintos.
```
