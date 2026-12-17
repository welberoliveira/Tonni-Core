"""Gera os catálogos locais dos levantamentos usados pelos protótipos."""

from collections import Counter
from argparse import ArgumentParser
import json
from pathlib import Path
import re


ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "Sistemas" / "Analises"
DESTINATION = ROOT / "protótipo" / "js" / "novos" / "inventarios"
CATEGORIES = {
    "logistica": "logistica",
    "advocacia": "advocacia",
    "contabilidade": "contabilidade",
    "recarga": "estacoes-de-recarga-de-veiculos-eletricos",
    "editais": "busca-de-editais",
    "videoconferencia": "comunicacao-corporativa-por-videochamada",
    "oticas": "oticas",
}
HEADING = re.compile(r"^#{3,5} ([PS]-\d+) · (.+)$")
METADATA = re.compile(r"^\*\*(.+?)\*\* · (.*)$")
ANCHOR = re.compile(r'<a id="([^"]+)"></a>')
CAPTURE = re.compile(r"\]\((capturas/[^)]+)\)")
DOCUMENTED = re.compile(r"^\|\s*(?:<a id=\"([^\"]+)\"></a>)?(D-\d+)\s*\|")
SSOTICA = re.compile(r'^\| <a id="(s-\d+)"></a>(S-\d+) \|')
SSOTICA_ROUTES = (
    (1, 1, "painel"), (2, 2, "notificacoes"), (3, 3, "base-conhecimento"), (4, 4, "indicacoes"),
    (5, 5, "clientes"), (6, 6, "importacao"), (7, 23, "clientes"), (24, 24, "receitas"),
    (25, 28, "produtos"), (29, 30, "lentes"), (31, 32, "produtos"), (33, 33, "regras-fiscais"),
    (34, 34, "historico-arquivos"), (35, 37, "promocoes"), (38, 41, "orcamentos"),
    (42, 51, "ordens-servico"), (52, 52, "vendas"), (53, 55, "pdv"), (56, 56, "vendas"),
    (57, 57, "fila-balcao"), (58, 58, "metas"), (59, 60, "pos-venda"), (61, 64, "campanhas"),
    (65, 65, "historico-sms"), (66, 66, "modelos-sms"), (67, 67, "eventos-sms"),
    (68, 68, "inventarios"), (69, 69, "estoque"), (70, 75, "compras"), (76, 77, "etiquetas"),
    (78, 82, "inventarios"), (83, 83, "movimentos"), (84, 84, "estoque"),
    (85, 88, "pagar"), (89, 94, "receber"), (95, 99, "sessoes-caixa"), (100, 100, "fluxo-financeiro"),
    (101, 101, "resultado"), (102, 102, "cartoes"), (103, 103, "antecipacoes"), (104, 104, "remessas"),
    (105, 105, "retornos-bancarios"), (106, 107, "zeiss"), (108, 108, "cheques"),
    (109, 109, "renegociacoes"), (110, 110, "trocas"), (111, 111, "contas"), (112, 115, "fiscal"),
    (116, 116, "produtos-vendidos"), (117, 117, "produtos-sem-giro"), (118, 118, "receitas-vencidas"),
    (119, 119, "aniversarios"), (120, 120, "relatorio-vendas"), (121, 121, "extrato-financeiro"),
    (122, 122, "relatorio-estoque"), (123, 123, "relatorio-caixas"), (124, 124, "relatorio-pagar"),
    (125, 125, "relatorio-receber"), (126, 126, "livro-receitas"), (127, 127, "regras-comissao"),
    (128, 128, "relatorio-comissoes"), (129, 129, "validade-produtos"), (130, 130, "equipes-comissao"),
    (131, 132, "regras-comissao"), (133, 133, "convenios"), (134, 134, "contas"),
    (135, 135, "formas-pagamento"), (136, 136, "grifes"), (137, 137, "medicos"),
    (138, 138, "responsaveis-tecnicos"), (139, 139, "grupos-produto"), (140, 140, "subgrupos-produto"),
    (141, 141, "plano-contas"), (142, 142, "resultado"), (143, 144, "regras-fiscais"),
    (145, 145, "tipos-documento"), (146, 146, "tratamentos"), (147, 147, "materiais"),
    (148, 148, "unidades-produto"), (149, 149, "cores"), (150, 150, "tamanhos"), (151, 151, "formatos"),
    (152, 152, "origens-cliente"), (153, 154, "tipos-os"), (155, 155, "etapas-os"),
    (156, 156, "situacoes-cobranca"), (157, 157, "modelos-permissoes"), (158, 158, "grupos-permissoes"),
    (159, 159, "lojas"), (160, 160, "fornecedores"), (161, 161, "equipe"), (162, 162, "usuarios"),
    (163, 163, "assinaturas"), (164, 164, "zeiss"), (165, 165, "capturas"), (166, 169, "lojas"),
    (170, 172, "config-fiscal"), (173, 183, "lojas"),
)


def parts(text):
    return [value.strip() for value in text.rstrip(".").split(" · ") if value.strip(" \u200b")]


def read_analysis(path):
    lines = path.read_text(encoding="utf-8-sig").splitlines()
    system = {
        "id": path.parent.name,
        "nome": lines[0].removeprefix("# "),
        "fonte": path.relative_to(ROOT).as_posix(),
        "telas": [],
        "recorrentes": [],
        "lacunas": [],
    }
    screen = None
    reading_fields = False
    reading_gaps = False
    for number, line in enumerate(lines, start=1):
        heading = HEADING.match(line)
        if heading:
            code, title = heading.groups()
            anchor = ANCHOR.search("\n".join(lines[max(0, number - 5):number - 1]))
            screen = {
                "id": code, "titulo": title, "linha": number,
                "ancora": anchor[1] if anchor else "",
                "campos": [], "acoes": [], "colunas": [], "secoes": [], "capturas": [],
            }
            system["telas"].append(screen)
            reading_fields = False
            continue
        if line.startswith("## "):
            screen = None
            reading_gaps = "Pendências de cobertura" in line
        if reading_gaps and line.startswith("- "):
            system["lacunas"].append({"texto": line[2:], "linha": number})
        if line.startswith("**Controles recorrentes** · "):
            system["recorrentes"] = parts(line.split(" · ", 1)[1])
        if screen is None:
            continue
        match = METADATA.match(line)
        if match:
            label, text = match.groups()
            key = {
                "Ações e controles visíveis": "acoes",
                "Colunas visíveis": "colunas",
                "Seções visíveis": "secoes",
            }.get(label)
            if key:
                screen[key] = parts(text)
                screen[key + "Linha"] = number
            if label == "Perfil":
                screen["perfil"] = text.rstrip(".")
        capture = CAPTURE.search(line)
        if capture:
            screen["capturas"].append(capture[1])
        if line.startswith("| Campo ou controle |"):
            reading_fields = True
            continue
        if not line.startswith("|"):
            reading_fields = False
        if reading_fields and line.startswith("| ") and not line.startswith("| ---"):
            values = [value.strip().replace(r"\|", "|") for value in re.split(r"(?<!\\)\|", line.strip("|"))]
            if len(values) != 4:
                raise ValueError(f"{path}:{number} esperava quatro colunas, encontrou {len(values)}")
            label, kind, required, options = values
            screen["campos"].append({
                "rotulo": label, "tipo": kind, "obrigatorio": required, "formato": options, "linha": number,
            })
    if not system["telas"]:
        raise ValueError(f"{path} sem telas reconhecidas")
    return system


def add_optical_evidence(path, system):
    rows = path.read_text(encoding="utf-8-sig").splitlines()
    section = None
    supplemental = []
    for number, line in enumerate(rows, start=1):
        if line.startswith("## "):
            section = line[3:]
        match = DOCUMENTED.match(line)
        if match:
            anchor, code = match.groups()
            cells = [item.strip().replace(r"\|", "|") for item in re.split(r"(?<!\\)\|", line.strip("|"))]
            title = cells[1]
            details = cells[2:]
            system["telas"].append({
                "id": code, "titulo": title, "linha": number, "ancora": anchor or "",
                "campos": [], "acoes": [], "colunas": [], "capturas": [],
                "secoes": [], "descricao": details,
                "evidencia": "Descrição documentada",
            })
        elif section and any(term in section for term in ("Campos condicionais", "fluxos combinados", "Referências visuais")):
            if line.strip():
                supplemental.append({"secao": section, "texto": line, "linha": number})
    system["complementos"] = supplemental
    for screen in system["telas"]:
        screen.setdefault("evidencia", "Observado na interface")


def add_ssotica_inventory(path, system):
    inventory = path.with_name("inventario.md")
    relative = inventory.relative_to(ROOT).as_posix()
    mapped = {number: route for start, end, route in SSOTICA_ROUTES for number in range(start, end + 1)}
    rows = inventory.read_text(encoding="utf-8-sig").splitlines()
    for number, line in enumerate(rows, start=1):
        match = SSOTICA.match(line)
        if not match:
            continue
        anchor, code = match.groups()
        _, title, controls, *details = [cell.strip() for cell in re.split(r"(?<!\\)\|", line.strip("|"))]
        screen_number = int(code[2:])
        system["telas"].append({
            "id": code, "titulo": title, "linha": number, "ancora": anchor,
            "arquivo": relative, "rota": mapped[screen_number], "campos": [], "acoes": [],
            "colunas": [], "capturas": [], "secoes": [], "descricao": [controls, *details],
            "evidencia": "Observado na interface · campos agrupados no inventário",
        })
    found = {int(row["id"][2:]) for row in system["telas"] if row["id"].startswith("S-")}
    if found != set(mapped) or len(system["telas"]) != len(mapped) + 1:
        raise ValueError(f"{inventory} tem destinos ausentes ou duplicados")
    system["telas"][0]["rota"] = "assinaturas"


def generate(product_filter=None):
    DESTINATION.mkdir(parents=True, exist_ok=True)
    for product, category in CATEGORIES.items():
        if product_filter and product != product_filter:
            continue
        paths = sorted((SOURCE / category).glob("*/analise.md"))
        if len(paths) != (8 if product == "oticas" else 3):
            raise ValueError(f"{category} tem {len(paths)} referências")
        sources = [read_analysis(path) for path in paths]
        if product == "oticas":
            for path, system in zip(paths, sources):
                add_optical_evidence(path, system)
                if system["id"] == "ssotica":
                    add_ssotica_inventory(path, system)
        counts = Counter()
        for source in sources:
            for screen in source["telas"]:
                counts[screen["id"][0]] += 1
                for key in ("campos", "acoes", "colunas", "capturas"):
                    counts[key] += len(screen[key])
        content = json.dumps(sources, ensure_ascii=False, indent=2)
        output = (
            "// Gerado de Sistemas/Analises por tools/gerar-inventarios-tonni.py.\n"
            "window.TonniInventario = " + content + ";\n"
        )
        (DESTINATION / f"{product}.js").write_text(output, encoding="utf-8", newline="\n")
        print(product, dict(counts))


if __name__ == "__main__":
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("--produto", choices=CATEGORIES)
    generate(parser.parse_args().produto)
