export const originalProducts = ["extintores", "sst", "climatizacao", "seguranca", "dedetizacao", "agua-e-gas", "energia-solar", "locacao"];
export const expansionProducts = ["editais", "logistica", "oticas", "advocacia", "contabilidade", "recarga", "videoconferencia"];
export const expansionEnabled = ["homologacao", "publicado"].includes(process.env.TONNI_EXPANSION_MODE);
export const products = expansionEnabled ? [...originalProducts, ...expansionProducts] : originalProducts;
