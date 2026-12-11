import DefaultTheme from 'vitepress/theme'
import Layout from './Layout.vue'
import ItemCatalogTable from './ItemCatalogTable.vue'
import TableFilter from './TableFilter.vue'
import CodeMode from './CodeMode.vue'
import './style.css'

export default {
  extends: DefaultTheme,
  Layout,
  enhanceApp({ app }) {
    app.component('ItemCatalogTable', ItemCatalogTable)
    app.component('TableFilter', TableFilter)
    app.component('CodeMode', CodeMode)
  }
}
